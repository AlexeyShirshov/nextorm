using System.Linq.Expressions;
using System.Reflection;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NextORM.Core;

// Lower scalar operands from the same prefix instructions used by the key. Decode the
// complete instruction before emitting text or reading a slot: an unsupported operator
// must not leave a partial parameter or evaluate a getter on a rejected translation.
internal static class IrSqlCompiler
{
    /// <summary>
    /// The single compilation entry (issue #549): emits one packed-IR root positioned by cursor
    /// against the already-prepared program. No authored Expression and no QueryCommand is
    /// accepted as emission input; provider context comes from the visitor, execution context
    /// (diagnostics, slot-source evaluation) from the analysis itself.
    /// </summary>
    internal static bool TryEmitFromCursor(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens.Cursor cursor, bool predicate)
        => TryEmitFromCursor(visitor, analysis, analysis.Body, cursor, predicate);

    internal static bool TryEmitFromCursor(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens? program, PackedShapeTokens.Cursor cursor, bool predicate)
    {
        if (visitor.IsParamMode || program is null)
            return false;

        return TryEmitCore(visitor, analysis, program, cursor, predicate);
    }

    private static bool TryEmitCore(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, PackedShapeTokens.Cursor cursorStart, bool predicate)
    {
        var command = analysis.CommandRef;
        var cursor = cursorStart;

        var node = cursor.Next(program);
        if (node.Kind != RawShapeTokenKind.Node)
            return false;
        if ((ExpressionType)node.Bits == ExpressionType.Lambda)
        {
            var count = cursor.Next(program);
            if (count.Kind != RawShapeTokenKind.Count)
                return false;
            for (var i = 0; i < count.Bits; i++)
                cursor.Next(program);
            node = cursor.Next(program);
        }
        if (node.Kind != RawShapeTokenKind.Node)
            return false;

        if ((ExpressionType)node.Bits is ExpressionType.Call or ExpressionType.New or ExpressionType.MemberAccess
            && TryEmitDecodedCallFromCursor(visitor, analysis, program, cursorStart, predicate))
        {
            QueryIrDiagnostics.OnDecodedSqlCallEmitted(analysis.CommandRef, analysis);
            return true;
        }

        // Resolve the whole clause without evaluating a slot. Then emit from the
        // instruction stream in SQL order; no user code runs in the validation pass.
        var check = cursor;
        if (!Compile(visitor, analysis, program, ref check, node, predicate, emit: false)
            || check.Next(program).Kind != RawShapeTokenKind.ExpressionEnd)
            return false;
        if (!Compile(visitor, analysis, program, ref cursor, node, predicate, emit: true))
            throw new InvalidOperationException("The resolved SQL operand changed during rendering.");
        if (predicate)
            QueryIrDiagnostics.OnDecodedSqlPredicateEmitted(command, analysis);
        return true;
    }

    private static bool TryEmitDecodedCallFromCursor(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, PackedShapeTokens.Cursor cursor, bool predicate)
    {
        if (!IrOperationDecoder.TryDecode(program, ref cursor, analysis.Captures, out var operations, analysis))
            return false;

        return TryEmitDecodedOperations(visitor, analysis, program, operations, predicate);
    }

    private static bool TryEmitDecodedOperations(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, IrOperation[] operations, bool predicate)
    {
        var call = operations[operations[0].NodeType == ExpressionType.Lambda ? 1 : 0];
        if (call.Symbol is MethodInfo refusedMethod
            && JsonExtractSqlTranslator.TryGetRefusal(refusedMethod, out var refusal))
            throw new NotSupportedException(refusal);
        if (call.Symbol is MethodInfo refusedDictionaryMethod
            && DictionarySqlTranslator.TryGetRefusal(refusedDictionaryMethod, out var dictionaryRefusal))
            throw new NotSupportedException(dictionaryRefusal);
        if (call.Symbol is MethodInfo refusedAggregateMethod
            && AdvancedAggregateTranslator.TryGetRefusal(refusedAggregateMethod, out var aggregateRefusal))
            throw new NotSupportedException(aggregateRefusal);
        if (call.Symbol is MethodInfo refusedExtendedMethod
            && ExtendedScalarFunctionTranslator.TryGetRefusal(refusedExtendedMethod,
                call.CallOperands is { } refusedExtendedArguments
                    ? refusedExtendedArguments.Length - (call.HasCallReceiver ? 1 : 0)
                    : 0,
                out var extendedRefusal, visitor.Dialect))
            throw new NotSupportedException(extendedRefusal);
        if (call.Symbol is MethodInfo refusedMySqlMethod
            && MySqlFunctionTranslator.TryGetRefusal(refusedMySqlMethod, out var mySqlRefusal))
            throw new NotSupportedException(mySqlRefusal);
        if (call.Symbol is MethodInfo refusedClickHouseMethod
            && ClickHouseNativeFunctionTranslator.TryGetRefusal(refusedClickHouseMethod, out var clickHouseRefusal))
            throw new NotSupportedException(clickHouseRefusal);
        if (call.Symbol is MethodInfo refusedSqlServerMethod
            && SqlServerFunctionRefusals.TryGetDiagnostic(refusedSqlServerMethod, out var sqlServerRefusal))
            throw new NotSupportedException(sqlServerRefusal);
        if (call.Symbol is MethodInfo columnMarkerMethod
            && columnMarkerMethod.DeclaringType == typeof(SqlFunctions)
            && columnMarkerMethod.Name == nameof(SqlFunctions.Column)
            && TryRenderDecodedColumnMarker(visitor, operations, call, out var columnMarkerSql))
        {
            visitor.Builder!.Append(columnMarkerSql);
            return true;
        }
        if (call.Symbol is MethodInfo pivotMarkerMethod
            && (pivotMarkerMethod.DeclaringType == typeof(PivotValues) || pivotMarkerMethod.DeclaringType == typeof(UnpivotValues))
            && TryRenderDecodedPivotMarker(visitor, operations, call, out var pivotMarkerSql))
        {
            visitor.Builder!.Append(pivotMarkerSql);
            return true;
        }
        if (!predicate && (call.NodeType is ExpressionType.Call or ExpressionType.New)
            && analysis.FindComputedSource(call.InstructionIndex) is { } foldedSource
            && InvocationSlotBinder.TryResolveSourceHandles(foldedSource, analysis.Captures, analysis.Handles, out var foldedHandles))
        {
            if (!ReferenceEquals(visitor.QueryProvider, analysis.CommandRef)
                || !foldedSource.TryEvaluate(analysis.CommandRef, foldedHandles, out var foldedValue))
                return false;
            visitor.NeedAliasForColumn = true;
            visitor.EmitPreparedFoldedParameter(foldedValue, stable: false, foldedSource);
            return true;
        }
        if (!predicate && TryRenderConcatWithComputedArguments(visitor, analysis, operations, call, out var concatenated))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(concatenated);
            return true;
        }
        if (TryRenderStringNullOrEmpty(visitor, analysis, operations, call, out var nullOrEmpty))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(nullOrEmpty);
            return true;
        }
        if (call.Symbol is MethodInfo sessionMethod
            && SessionInfoFunctionTranslator.TryRender(visitor, sessionMethod, out var sessionSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(sessionSql);
            return true;
        }
        if (call.Symbol is MethodInfo uuidMethod
            && UuidFunctionTranslator.TryRender(visitor, uuidMethod, out var uuidSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(uuidSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var vectorOwner } vectorMethod
            && vectorOwner == typeof(PostgresFunctions)
            && !vectorMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: >= 2 } vectorArguments
            && TryRenderDecodedPostgresVectorCall(visitor, analysis, operations, vectorMethod, vectorArguments, out var vectorSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(vectorSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var markerOwner } markerMethod
            && markerOwner == typeof(SqlFunctions)
            && markerMethod.IsStatic
            && !call.HasCallReceiver
            && markerMethod.Name is nameof(SqlFunctions.VectorDistance) or nameof(SqlFunctions.VectorSearchDistance)
            && call.CallOperands is { Length: 3 or 4 } markerArguments
            && TryRenderDecodedVectorDistanceMarker(visitor, analysis, operations, markerMethod, markerArguments, out var markerSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(markerSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var rangeOwner } rangeMethod
            && rangeOwner == typeof(PostgresFunctions)
            && !rangeMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: >= 1 and <= 5 } rangeArguments
            && TryRenderDecodedPostgresRangeCall(visitor, analysis, operations, rangeMethod, rangeArguments, out var rangeSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(rangeSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var orderedOwner } orderedMethod
            && orderedOwner == typeof(PostgresFunctions)
            && !orderedMethod.IsStatic
            && call.HasCallReceiver
            && (orderedMethod.Name is nameof(PostgresFunctions.percentile_cont)
                or nameof(PostgresFunctions.percentile_disc)
                or nameof(PostgresFunctions.median)
                or nameof(PostgresFunctions.mode)
                or nameof(PostgresFunctions.percentile))
            && call.CallOperands is { Length: 2 or 3 } orderedArguments
            && TryRenderDecodedPostgresOrderedSetAggregate(visitor, analysis, operations, orderedMethod, orderedArguments, out var orderedSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(orderedSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var scalarOwner } scalarMethod
            && scalarOwner is not null
            && !scalarMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: >= 1 } scalarArguments
            && TryRenderDecodedProviderScalarCall(visitor, analysis, operations, scalarMethod, scalarArguments, out var scalarSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(scalarSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var jsonOwner } jsonMethod
            && jsonOwner == typeof(PostgresFunctions)
            && (jsonMethod.Name is nameof(PostgresFunctions.to_json) or nameof(PostgresFunctions.to_jsonb)
                or nameof(PostgresFunctions.json_array_length) or nameof(PostgresFunctions.jsonb_array_length)
                or nameof(PostgresFunctions.json_typeof) or nameof(PostgresFunctions.jsonb_typeof)
                or nameof(PostgresFunctions.jsonb_strip_nulls) or nameof(PostgresFunctions.jsonb_pretty)
                or nameof(PostgresFunctions.json_scalar) or nameof(PostgresFunctions.row_to_json)
                or nameof(PostgresFunctions.json_cast) or nameof(PostgresFunctions.json)
                or nameof(PostgresFunctions.json_serialize) or nameof(PostgresFunctions.jsonpath))
            && !jsonMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var jsonValue]
            && TryRenderDecodedPostgresJsonScalarFunction(visitor, analysis, operations, jsonMethod, jsonValue, out var jsonSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(jsonSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var pathOwner } pathMethod
            && pathOwner == typeof(PostgresFunctions)
            && (pathMethod.Name is nameof(PostgresFunctions.jsonb_path_exists)
                or nameof(PostgresFunctions.jsonb_path_match)
                or nameof(PostgresFunctions.jsonb_path_query_first)
                or nameof(PostgresFunctions.jsonb_path_query_array)
                or nameof(PostgresFunctions.json_value)
                or nameof(PostgresFunctions.json_query))
            && !pathMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var pathDocument, var pathText]
            && TryRenderDecodedPostgresJsonPathFunction(visitor, analysis, operations, pathMethod, pathDocument, pathText, out var pathSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(pathSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var existsPathOwner, Name: nameof(PostgresFunctions.json_exists) } existsPathMethod
            && existsPathOwner == typeof(PostgresFunctions)
            && existsPathMethod.GetParameters().Length == 3
            && !existsPathMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var existsDocument, var existsPath, _]
            && TryRenderDecodedPostgresJsonPathFunction(visitor, analysis, operations, existsPathMethod, existsDocument, existsPath, out var existsPathSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(existsPathSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var tzOwner } tzMethod
            && tzOwner == typeof(PostgresFunctions)
            && (tzMethod.Name is nameof(PostgresFunctions.jsonb_path_exists_tz)
                or nameof(PostgresFunctions.jsonb_path_match_tz)
                or nameof(PostgresFunctions.jsonb_path_query_array_tz)
                or nameof(PostgresFunctions.jsonb_path_query_first_tz))
            && !tzMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var tzDocument, var tzPath, var tzVariables, var tzSilent]
            && TryRenderDecodedPostgresJsonPathTz(visitor, analysis, operations, tzMethod, tzDocument, tzPath, tzVariables, tzSilent, out var tzSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(tzSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var operatorOwner } operatorMethod
            && operatorOwner == typeof(PostgresFunctions)
            && (operatorMethod.Name is nameof(PostgresFunctions.json_contains)
                or nameof(PostgresFunctions.json_exists)
                or nameof(PostgresFunctions.jsonb_delete)
                or nameof(PostgresFunctions.json_concat))
            && !operatorMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var operatorLeft, var operatorRight]
            && TryRenderDecodedPostgresJsonOperator(visitor, analysis, operations, operatorMethod, operatorLeft, operatorRight, out var operatorSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(operatorSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var aggregateOwner } aggregateMethod
            && aggregateOwner == typeof(PostgresFunctions)
            && (aggregateMethod.Name is nameof(PostgresFunctions.json_agg)
                or nameof(PostgresFunctions.jsonb_agg)
                or nameof(PostgresFunctions.json_object_agg)
                or nameof(PostgresFunctions.jsonb_object_agg))
            && !aggregateMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: 2 or 3 } aggregateArguments
            && TryRenderDecodedPostgresJsonAggregate(visitor, analysis, operations, aggregateMethod, aggregateArguments, out var aggregateSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(aggregateSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var variadicJsonOwner }
                variadicJsonMethod
            && variadicJsonOwner == typeof(PostgresFunctions)
            && (variadicJsonMethod.Name is nameof(PostgresFunctions.json_build_array) or nameof(PostgresFunctions.jsonb_build_array)
                or nameof(PostgresFunctions.json_build_object) or nameof(PostgresFunctions.jsonb_build_object)
                or nameof(PostgresFunctions.json_array) or nameof(PostgresFunctions.jsonb_array))
            && !variadicJsonMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var jsonArray]
            && TryRenderDecodedPostgresJsonArrayBuilder(visitor, analysis, operations, variadicJsonMethod, jsonArray, out var jsonArraySql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(jsonArraySql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var textJsonOwner } textJsonMethod
            && textJsonOwner == typeof(SqlServerFunctions)
            && (textJsonMethod.Name is nameof(SqlServerFunctions.json_value)
                or nameof(SqlServerFunctions.json_query)
                or nameof(SqlServerFunctions.json_modify)
                or nameof(SqlServerFunctions.isjson))
            && !textJsonMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: 2 or 3 or 4 } textJsonArguments
            && TryRenderDecodedSqlServerTextJson(visitor, analysis, operations, textJsonMethod, textJsonArguments, out var textJsonSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(textJsonSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var xmlOwner } xmlMethod
            && xmlOwner == typeof(SqlServerFunctions)
            && (xmlMethod.Name is nameof(SqlServerFunctions.xml_value)
                or nameof(SqlServerFunctions.xml_query) or nameof(SqlServerFunctions.xml_exist))
            && !xmlMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: 3 or 4 } xmlArguments
            && TryRenderDecodedSqlServerXml(visitor, analysis, operations, xmlMethod, xmlArguments, out var xmlSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(xmlSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var accessOwner } accessMethod
            && accessOwner == typeof(PostgresFunctions)
            && (accessMethod.Name is nameof(PostgresFunctions.json_get)
                or nameof(PostgresFunctions.json_get_text)
                or nameof(PostgresFunctions.json_get_path)
                or nameof(PostgresFunctions.json_get_path_text))
            && !accessMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var accessDocument, var accessKey]
            && TryRenderDecodedPostgresJsonAccess(visitor, analysis, operations, accessMethod, accessDocument, accessKey, out var accessSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(accessSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var extractOwner } extractMethod
            && extractOwner == typeof(PostgresFunctions)
            && (extractMethod.Name is nameof(PostgresFunctions.json_extract_path)
                or nameof(PostgresFunctions.json_extract_path_text)
                or nameof(PostgresFunctions.jsonb_extract_path)
                or nameof(PostgresFunctions.jsonb_extract_path_text))
            && !extractMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var extractDocument, var extractPath]
            && TryRenderDecodedPostgresJsonExtractPath(visitor, analysis, operations, extractMethod, extractDocument, extractPath, out var extractSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(extractSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var chKeyOwner } chKeyMethod
            && chKeyOwner == typeof(ClickHouseFunctions)
            && (chKeyMethod.Name is nameof(ClickHouseFunctions.json_key)
                or nameof(ClickHouseFunctions.json_merge_patch)
                or nameof(ClickHouseFunctions.json_extract_keys)
                or nameof(ClickHouseFunctions.json_extract_array_raw)
                or nameof(ClickHouseFunctions.json_extract_keys_and_values)
                or nameof(ClickHouseFunctions.json_extract_keys_and_values_raw))
            && !chKeyMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: >= 2 and <= 4 } chKeyArguments
            && TryRenderDecodedClickHouseJsonExtractArgs(visitor, analysis, operations, chKeyMethod, chKeyArguments, out var chKeySql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(chKeySql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var jsonExtractOwner } jsonExtractMethod
            && jsonExtractOwner == typeof(ClickHouseFunctions)
            && (jsonExtractMethod.Name is nameof(ClickHouseFunctions.json_extract_string)
                or nameof(ClickHouseFunctions.json_extract_int)
                or nameof(ClickHouseFunctions.json_extract_float)
                or nameof(ClickHouseFunctions.json_extract_bool)
                or nameof(ClickHouseFunctions.json_extract_raw)
                or nameof(ClickHouseFunctions.json_has)
                or nameof(ClickHouseFunctions.json_length)
                or nameof(ClickHouseFunctions.json_type)
                or nameof(ClickHouseFunctions.visit_param_extract_string)
                or nameof(ClickHouseFunctions.visit_param_extract_int)
                or nameof(ClickHouseFunctions.visit_param_extract_float)
                or nameof(ClickHouseFunctions.visit_param_extract_bool)
                or nameof(ClickHouseFunctions.visit_param_extract_raw)
                or nameof(ClickHouseFunctions.json_extract_uint)
                or nameof(ClickHouseFunctions.simple_json_extract_raw)
                or nameof(ClickHouseFunctions.simple_json_extract_string)
                or nameof(ClickHouseFunctions.simple_json_extract_int)
                or nameof(ClickHouseFunctions.simple_json_extract_uint)
                or nameof(ClickHouseFunctions.simple_json_extract_float)
                or nameof(ClickHouseFunctions.simple_json_extract_bool))
            && !jsonExtractMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var jsonExtractLeft, var jsonExtractRight]
            && TryRenderDecodedClickHouseJsonExtractPlain(visitor, analysis, operations, jsonExtractMethod, jsonExtractLeft, jsonExtractRight, out var jsonExtractSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(jsonExtractSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var chPathOwner } chPathMethod
            && chPathOwner == typeof(ClickHouseFunctions)
            && (chPathMethod.Name is nameof(ClickHouseFunctions.json_value)
                or nameof(ClickHouseFunctions.json_query)
                or nameof(ClickHouseFunctions.json_exists))
            && !chPathMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var chPathLeft, var chPathRight]
            && TryRenderDecodedClickHouseJsonExtractPath(visitor, analysis, operations, chPathMethod, chPathLeft, chPathRight, out var chPathSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(chPathSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var chCheckOwner } chCheckMethod
            && chCheckOwner == typeof(ClickHouseFunctions)
            && (chCheckMethod.Name is nameof(ClickHouseFunctions.is_valid_json) or nameof(ClickHouseFunctions.json_array_length))
            && !chCheckMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var chCheckArgument]
            && TryRenderDecodedClickHouseJsonExtractCheck(visitor, analysis, operations, chCheckMethod, chCheckArgument, out var chCheckSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(chCheckSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var chNativeOwner } chNativeMethod
            && chNativeOwner == typeof(ClickHouseFunctions)
            && (chNativeMethod.Name is nameof(ClickHouseFunctions.json_all_paths)
                or nameof(ClickHouseFunctions.json_all_paths_with_types)
                or nameof(ClickHouseFunctions.to_json_string)
                or nameof(ClickHouseFunctions.json_dynamic_paths)
                or nameof(ClickHouseFunctions.json_dynamic_paths_with_types)
                or nameof(ClickHouseFunctions.json_shared_data_paths)
                or nameof(ClickHouseFunctions.json_shared_data_paths_with_types))
            && !chNativeMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var chNativeArgument]
            && TryRenderDecodedClickHouseNativeJson(visitor, analysis, operations, chNativeMethod, chNativeArgument, out var chNativeSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(chNativeSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var dictOwner } dictMethod
            && dictOwner == typeof(ClickHouseFunctions)
            && (dictMethod.Name is nameof(ClickHouseFunctions.dict_get)
                or nameof(ClickHouseFunctions.dict_get_or_default)
                or nameof(ClickHouseFunctions.dict_get_or_null)
                or nameof(ClickHouseFunctions.dict_get_all)
                or nameof(ClickHouseFunctions.dict_get_descendants)
                or nameof(ClickHouseFunctions.dict_has)
                or nameof(ClickHouseFunctions.dict_get_hierarchy)
                or nameof(ClickHouseFunctions.dict_get_children)
                or nameof(ClickHouseFunctions.dict_is_in))
            && !dictMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: >= 3 } dictArguments
            && TryRenderDecodedClickHouseDictionary(visitor, analysis, operations, dictMethod, dictArguments, out var dictSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(dictSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var regionOwner } regionMethod
            && regionOwner == typeof(ClickHouseFunctions)
            && (regionMethod.Name is nameof(ClickHouseFunctions.region_to_name)
                or nameof(ClickHouseFunctions.region_to_city)
                or nameof(ClickHouseFunctions.region_to_area)
                or nameof(ClickHouseFunctions.region_to_district)
                or nameof(ClickHouseFunctions.region_to_country)
                or nameof(ClickHouseFunctions.region_to_continent)
                or nameof(ClickHouseFunctions.region_to_top_continent)
                or nameof(ClickHouseFunctions.region_to_population)
                or nameof(ClickHouseFunctions.region_hierarchy)
                or nameof(ClickHouseFunctions.region_in))
            && !regionMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: >= 2 and <= 4 } regionArguments
            && TryRenderDecodedClickHouseRegion(visitor, analysis, operations, regionMethod, regionArguments, out var regionSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(regionSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var chArrayOwner } chArrayMethod
            && chArrayOwner == typeof(ClickHouseFunctions)
            && (chArrayMethod.Name is nameof(ClickHouseFunctions.length)
                or nameof(ClickHouseFunctions.has)
                or nameof(ClickHouseFunctions.index_of)
                or nameof(ClickHouseFunctions.has_any)
                or nameof(ClickHouseFunctions.has_all)
                or nameof(ClickHouseFunctions.starts_with)
                or nameof(ClickHouseFunctions.ends_with)
                or nameof(ClickHouseFunctions.has_substr)
                or nameof(ClickHouseFunctions.array_distinct)
                or nameof(ClickHouseFunctions.array_avg)
                or nameof(ClickHouseFunctions.array_sum)
                or nameof(ClickHouseFunctions.array_min)
                or nameof(ClickHouseFunctions.array_max)
                or nameof(ClickHouseFunctions.array_product)
                or nameof(ClickHouseFunctions.count_equal)
                or nameof(ClickHouseFunctions.array_sort)
                or nameof(ClickHouseFunctions.array_reverse)
                or nameof(ClickHouseFunctions.array_join)
                or nameof(ClickHouseFunctions.array_string_concat)
                or nameof(ClickHouseFunctions.split_by_char)
                or nameof(ClickHouseFunctions.range)
                or nameof(ClickHouseFunctions.array_enumerate)
                or nameof(ClickHouseFunctions.array_cum_sum)
                or nameof(ClickHouseFunctions.array_slice)
                or nameof(ClickHouseFunctions.array_push_back)
                or nameof(ClickHouseFunctions.array_element)
                or nameof(ClickHouseFunctions.array_enumerate_dense)
                or nameof(ClickHouseFunctions.array_zip)
                or nameof(ClickHouseFunctions.array_difference)
                or nameof(ClickHouseFunctions.array_compact)
                or nameof(ClickHouseFunctions.array_pop_back)
                or nameof(ClickHouseFunctions.array_pop_front)
                or nameof(ClickHouseFunctions.array_push_front)
                or nameof(ClickHouseFunctions.array_resize)
                or nameof(ClickHouseFunctions.array_rotate_left)
                or nameof(ClickHouseFunctions.array_rotate_right)
                or nameof(ClickHouseFunctions.array_reverse_sort)
                or nameof(ClickHouseFunctions.array_shingles)
                or nameof(ClickHouseFunctions.array_with_constant)
                or nameof(ClickHouseFunctions.array_jaccard_index)
                or nameof(ClickHouseFunctions.array_similarity)
                or nameof(ClickHouseFunctions.array_shift_left)
                or nameof(ClickHouseFunctions.array_shift_right)
                or nameof(ClickHouseFunctions.array_random_sample)
                or nameof(ClickHouseFunctions.array_partial_sort)
                or nameof(ClickHouseFunctions.array_remove)
                or nameof(ClickHouseFunctions.array_top_k)
                or nameof(ClickHouseFunctions.array_bottom_k)
                or nameof(ClickHouseFunctions.array_transpose)
                or nameof(ClickHouseFunctions.array_cum_sum_non_negative))
            && !chArrayMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: >= 2 and <= 5 } chArrayArguments
            && TryRenderDecodedClickHouseArrayFunction(visitor, analysis, operations, chArrayMethod, chArrayArguments, out var chArraySql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(chArraySql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var guardedArrayOwner } guardedArrayMethod
            && guardedArrayOwner == typeof(PostgresFunctions)
            && (guardedArrayMethod.Name is nameof(PostgresFunctions.array_sort) or nameof(PostgresFunctions.array_reverse))
            && !guardedArrayMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var guardedArrayArgument]
            && TryRenderDecodedPostgresGuardedArrayFunction(visitor, analysis, operations, guardedArrayMethod, guardedArrayArgument, out var guardedArraySql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(guardedArraySql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var arrayElementOwner, Name: nameof(PostgresFunctions.array_element) } arrayElementMethod
            && arrayElementOwner == typeof(PostgresFunctions)
            && !arrayElementMethod.IsStatic
            && arrayElementMethod.GetParameters().Length is >= 2 and <= 7
            && call.HasCallReceiver
            && call.CallOperands is { Length: >= 3 and <= 8 } arrayElementArguments
            && TryRenderDecodedPostgresArrayElement(visitor, analysis, operations, arrayElementMethod, arrayElementArguments, out var arrayElementSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(arrayElementSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var arrayElementExtensionOwner, Name: nameof(PostgresFunctions.array_element) } arrayElementExtensionMethod
            && arrayElementExtensionOwner == typeof(PostgresArrayElementExtensions)
            && arrayElementExtensionMethod.IsStatic
            && !call.HasCallReceiver
            && arrayElementExtensionMethod.GetParameters().Length is >= 3 and <= 8
            && call.CallOperands is { Length: >= 3 and <= 8 } arrayElementExtensionArguments
            && TryRenderDecodedPostgresArrayElement(visitor, analysis, operations, arrayElementExtensionMethod, arrayElementExtensionArguments, out var arrayElementExtensionSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(arrayElementExtensionSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var anyAllOwner, Name: var anyAllName } anyAllMethod
            && anyAllOwner == typeof(PostgresFunctions)
            && anyAllName is nameof(PostgresFunctions.any) or nameof(PostgresFunctions.all)
            && !anyAllMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: 2 or 3 } anyAllArguments
            && TryRenderDecodedPostgresAnyAll(visitor, analysis, operations, anyAllMethod, anyAllArguments, out var anyAllSql, out var anyAllNeedAlias))
        {
            if (anyAllNeedAlias)
                visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(anyAllSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var pgArrayOwner } pgArrayMethod
            && pgArrayOwner == typeof(PostgresFunctions)
            && (pgArrayMethod.Name is nameof(PostgresFunctions.cardinality)
                or nameof(PostgresFunctions.array_length)
                or nameof(PostgresFunctions.array_ndims)
                or nameof(PostgresFunctions.array_lower)
                or nameof(PostgresFunctions.array_upper)
                or nameof(PostgresFunctions.array_to_string)
                or nameof(PostgresFunctions.array_position)
                or nameof(PostgresFunctions.array_append)
                or nameof(PostgresFunctions.array_prepend)
                or nameof(PostgresFunctions.array_cat)
                or nameof(PostgresFunctions.array_remove)
                or nameof(PostgresFunctions.array_replace)
                or nameof(PostgresFunctions.array_fill)
                or nameof(PostgresFunctions.array_dims)
                or nameof(PostgresFunctions.array_positions)
                or nameof(PostgresFunctions.array_shuffle)
                or nameof(PostgresFunctions.array_sample)
                or nameof(PostgresFunctions.trim_array)
                or nameof(PostgresFunctions.string_to_array))
            && !pgArrayMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is { Length: 2 or 3 or 4 } pgArrayArguments
            && TryRenderDecodedPostgresArrayFunction(visitor, analysis, operations, pgArrayMethod, pgArrayArguments, out var pgArraySql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(pgArraySql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var pgArrayOpOwner } pgArrayOpMethod
            && pgArrayOpOwner == typeof(PostgresFunctions)
            && (pgArrayOpMethod.Name is nameof(PostgresFunctions.array_contains)
                or nameof(PostgresFunctions.array_contained_by)
                or nameof(PostgresFunctions.array_overlaps)
                or nameof(PostgresFunctions.array_concat))
            && !pgArrayOpMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var pgArrayLeft, var pgArrayRight]
            && TryRenderDecodedPostgresArrayOperator(visitor, analysis, operations, pgArrayOpMethod, pgArrayLeft, pgArrayRight, out var pgArrayOpSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(pgArrayOpSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var arrayToJsonOwner, Name: nameof(PostgresFunctions.array_to_json) } arrayToJsonMethod
            && arrayToJsonOwner == typeof(PostgresFunctions)
            && !arrayToJsonMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var arrayToJsonOperand]
            && TryRenderDecodedPostgresArrayToJson(visitor, analysis, operations, arrayToJsonMethod, arrayToJsonOperand, out var arrayToJsonSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(arrayToJsonSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var keySetOwner } keySetMethod
            && keySetOwner == typeof(PostgresFunctions)
            && (keySetMethod.Name is nameof(PostgresFunctions.json_exists_any) or nameof(PostgresFunctions.json_exists_all))
            && !keySetMethod.IsStatic
            && call.HasCallReceiver
            && call.CallOperands is [_, var keySetDocument, var keySetPath]
            && TryRenderDecodedPostgresJsonArrayKeyOperator(visitor, analysis, operations, keySetMethod, keySetDocument, keySetPath, out var keySetSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(keySetSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var laxOwner, Name: nameof(PostgresFunctions.jsonb_set_lax) } laxMethod
            && laxOwner == typeof(PostgresFunctions)
            && !laxMethod.IsStatic
            && laxMethod.GetParameters().Length == 5
            && call.HasCallReceiver
            && call.CallOperands is [_, var laxDocument, var laxPath, var laxValue, var laxCreate, var laxTreatment]
            && TryRenderDecodedPostgresJsonbSetLax(visitor, analysis, operations, laxMethod, laxDocument, laxPath, laxValue, laxCreate, laxTreatment, out var laxSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(laxSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var setOwner } setMethod
            && setOwner == typeof(PostgresFunctions)
            && (setMethod.Name is nameof(PostgresFunctions.jsonb_set) or nameof(PostgresFunctions.jsonb_insert))
            && !setMethod.IsStatic
            && setMethod.GetParameters().Length is 3 or 4
            && call.HasCallReceiver
            && call.CallOperands is { Length: 4 or 5 } setArguments
            && TryRenderDecodedPostgresJsonbSetInsert(visitor, analysis, operations, setMethod, setArguments, out var setSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(setSql);
            return true;
        }
        if (!predicate && TryRenderDecodedStringJoin(visitor, analysis, operations, call, out var joined))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(joined);
            return true;
        }
        if (!predicate
            && call.Symbol is MethodInfo { DeclaringType: var splitProjectionOwner, Name: nameof(string.Split) } splitProjectionMethod
            && splitProjectionOwner == typeof(string) && !splitProjectionMethod.IsStatic
            && TryRenderDecodedClickHouseSplitArrayOperand(visitor, analysis, operations,
                operations[0].NodeType == ExpressionType.Lambda ? 1 : 0, out var splitProjectionSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(splitProjectionSql);
            return true;
        }
        if (!predicate && TryRenderDecodedFormat(visitor, operations, call, out var formatted, analysis))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(formatted);
            return true;
        }
        if (!predicate && TryRenderFormattedToString(visitor, operations, call, out var formattedValue, analysis))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(formattedValue);
            return true;
        }
        if (TryRenderDynamicStoreFact(visitor, analysis, operations, call, predicate, out var storeFact))
        {
            visitor.Builder!.Append(storeFact);
            if (!predicate && call.Symbol is MethodInfo && call.CallOperands is [_, var key])
                visitor.ColumnName = operations[key].Operand.LiteralValue as string;
            return true;
        }
        if (!predicate && (TryRenderDecodedWindow(visitor, analysis, operations, call, out var window)
            || TryRenderBoundPercentile(visitor, analysis, operations, call, out window)
            || TryRenderCapturedWindowSpecification(visitor, analysis, operations, call, out window)
            || TryRenderCapturedWindowKey(visitor, analysis, operations, call, out window)))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(window);
            return true;
        }
        if (!predicate && TryRenderInlineTupleElement(visitor, operations, call, out var element, analysis))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(element);
            return true;
        }
        if (!predicate && TryRenderTuple(visitor, operations, call, out var tupleSql, analysis: analysis))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(tupleSql);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var regexType } && regexType == typeof(Regex)
            && predicate == (call.ResultType == typeof(bool))
            && TryRenderRegex(visitor, analysis, operations, call, out var regexSql))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(regexSql);
            return true;
        }
        if (!predicate && TryRenderScalarCall(visitor, operations, call, out var functionSql, analysis))
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(functionSql);
            return true;
        }

        if (call.Symbol is MethodInfo { DeclaringType: var nullSafeOwner } nullSafeMethod
            && typeof(CommonFunctions).IsAssignableFrom(nullSafeOwner)
            && nullSafeMethod.Name is nameof(CommonFunctions.is_distinct_from) or nameof(CommonFunctions.is_not_distinct_from)
            && call.HasCallReceiver
            && call.CallOperands is [_, var nullSafeLeft, var nullSafeRight]
            && TryRenderDecodedNullSafeComparison(visitor, analysis, operations, nullSafeMethod, nullSafeLeft, nullSafeRight, out var nullSafeSql))
        {
            visitor.Builder!.Append(nullSafeSql);
            return true;
        }

        if (call.Symbol is MethodInfo { DeclaringType: var owner } function && owner == typeof(CommonFunctions))
        {
            if (!predicate && TryRenderDecodedString(visitor, operations, call, false, out var collated, analysis: analysis))
            {
                visitor.NeedAliasForColumn = true;
                visitor.Builder!.Append(collated);
                return true;
            }
            if (function.Name != nameof(CommonFunctions.like)
                || call.CallOperands is not { Length: 3 or 4 } like
                || !TryRenderDecodedLikeOperand(visitor, analysis, operations, like[1], false, out var value))
                return false;
            var escapeClause = "";
            if (like.Length == 4)
            {
                var literal = operations[like[3]].Operand;
                if (literal.Kind != IrOperandKind.Literal || literal.LiteralValue is not (string or char))
                    return false;
                escapeClause = visitor.Dialect.MakeLikeEscape(literal.LiteralValue.ToString()!, visitor.KeywordCase);
            }
            if (!TryRenderStringArgument(visitor, analysis, operations, like[2], null, out var likePattern, out _))
                return false;
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(visitor.Dialect.MakeBooleanPredicate(
                $"{value} {visitor.Kw("like")} {likePattern}{escapeClause}", visitor.IsPredicateContext));
            return true;
        }

        if (call.Symbol is not MethodInfo { DeclaringType: var declaring } stringMethod
            || declaring != typeof(string) || !call.HasCallReceiver
            || call.CallOperands is not { Length: 2 or 3 } operands)
            return false;
        LikePosition? position = stringMethod.Name switch
        {
            nameof(string.StartsWith) => LikePosition.StartsWith,
            nameof(string.EndsWith) => LikePosition.EndsWith,
            nameof(string.Contains) => LikePosition.Contains,
            _ => null
        };
        if (position is null || operations[operands[1]].ResultType != typeof(string))
            return false;

        var ordinal = operands.Length == 3;
        var ignoreCase = false;
        if (ordinal)
        {
            if (operations[operands[2]].Operand is not { Kind: IrOperandKind.Literal,
                    LiteralValue: StringComparison comparison }
                || comparison is not (StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase)
                || !visitor.Dialect.SupportsOrdinalComparison)
                return false;
            ignoreCase = comparison == StringComparison.OrdinalIgnoreCase;
            if (!ignoreCase && !visitor.Dialect.SupportsOrdinalLike)
                return false;
        }

        if (!TryRenderDecodedLikeOperand(visitor, analysis, operations, operands[0], ordinal, out var receiver))
            return false;
        if (!TryRenderStringArgument(visitor, analysis, operations, operands[1], position, out var pattern, out var escaped))
            return false;
        visitor.NeedAliasForColumn = true;
        visitor.Builder!.Append(StringFunctionTranslator.RenderStringLike(visitor, receiver, pattern, escaped, ordinal, ignoreCase));
        return true;
    }

    private static bool TryRenderDynamicStoreFact(BaseExpressionVisitor visitor, QueryAnalysis analysis, IrOperation[] operations,
        IrOperation operation, bool predicate, out string sql)
    {
        sql = "";
        IrOperation store;
        string? key = null;
        var indexer = !predicate && operation.Symbol is MethodInfo { Name: "get_Item" };
        if ((indexer || (predicate && operation.Symbol is MethodInfo { Name: "ContainsKey" }))
            && operation.HasCallReceiver && operation.CallOperands is [var receiver, var argument]
            && operations[argument].Operand is { Kind: IrOperandKind.Literal, LiteralValue: string text })
        {
            store = operations[receiver];
            key = text;
        }
        else if (!predicate && operation.Symbol is PropertyInfo { Name: "Count" }
            && operation.ChildIndex is int owner)
            store = operations[owner];
        else
            return false;

        if (store.Operand is not { Kind: IrOperandKind.Column, Member: PropertyInfo property,
            SourceType: { } entityType, AliasOrdinal: -1 } storeOperand
            || (storeOperand.ProjectionSlot is null
                ? entityType != visitor.EntityType
                : !ReferenceEquals(visitor.QueryProvider, analysis.CommandRef) || !IsDirectProjectionSource(analysis.CommandRef, storeOperand.ProjectionType, storeOperand.ProjectionSlot.Value))
            || !DataContextCache.Metadata.TryGetValue(entityType, out var metadata)
            || metadata.DynamicColumnsStore?.PropertyInfo.Equals(property) != true)
            return false;

        if (indexer)
        {
            string? alias = null;
            if (visitor.ColumnsProvider.HasAliases && !visitor.DontNeedAlias)
            {
                var occurrence = storeOperand.ProjectionSlot is int slot
                    ? ProjectionAliasCache.GetOccurrence(visitor.EntityType, slot - 1) : null;
                // The decoded store above belongs to the direct entity parameter,
                // not a projection slot or injected navigation occurrence.
                if (storeOperand.ProjectionSlot is null
                        && (analysis.Roots.Joins is { Length: > 0 })
                    || visitor.ColumnsProvider.FindAlias(entityType, occurrence, false, visitor.IncludeNestedSources) is not int index
                    || (alias = visitor.AliasProvider?.FindAlias(index)) is null)
                    return false;
            }
            DynamicColumnSet.ValidateKey(key!);
            using var renderer = visitor.Clone();
            if (alias is not null)
                renderer.Builder!.Append(alias).Append('.');
            renderer.AppendAlwaysQuotedIdentifier(key!);
            sql = renderer.ToString();
            return true;
        }

        sql = key is null
            ? DynamicColumnsStoreTranslator.BoundStoreCount(visitor, entityType, metadata)
                .ToString(System.Globalization.CultureInfo.InvariantCulture)
            : DynamicColumnsStoreTranslator.BoundStoreContains(visitor, entityType, metadata, key) ? "1 = 1" : "1 = 0";
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonScalarFunction(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int valueIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (method.Name is nameof(PostgresFunctions.json_scalar) or nameof(PostgresFunctions.json)
            or nameof(PostgresFunctions.json_serialize))
            JsonSqlTranslator.RequireJsonSupport(visitor, method.Name);
        else
            JsonSqlTranslator.RequireJsonSupport(visitor);
        if (method.GetParameters().Length != 1)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, valueIndex, out var value))
            return false;
        sql = method.Name switch
        {
            nameof(PostgresFunctions.json_cast) => visitor.Kw("cast(") + value + visitor.Kw(" as jsonb)"),
            nameof(PostgresFunctions.jsonpath) => visitor.Kw("cast(") + value + visitor.Kw(" as jsonpath)"),
            nameof(PostgresFunctions.json) => $"{method.Name}({visitor.Kw("cast(")}{value}{visitor.Kw(" as text) format json")})",
            nameof(PostgresFunctions.json_serialize) => $"{method.Name}({visitor.Kw("cast(")}{value}{visitor.Kw(" as text) format json")}{visitor.Kw(" returning text")})",
            _ => $"{method.Name}({value})",
        };
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonPathFunction(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int documentIndex, int pathIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor);
        if (method.GetParameters().Length is not (2 or 3))
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, documentIndex, out var document)
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, pathIndex, out var path))
            return false;
        sql = $"{method.Name}({document}{visitor.Kw(", cast(")}{path}{visitor.Kw(" as jsonpath))")}";
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonOperator(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int leftIndex, int rightIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor);
        var op = method.Name switch
        {
            nameof(PostgresFunctions.json_contains) => "@>",
            nameof(PostgresFunctions.json_exists) => "?",
            nameof(PostgresFunctions.jsonb_delete) => "-",
            nameof(PostgresFunctions.json_concat) => "||",
            _ => null,
        };
        if (op is null || method.GetParameters().Length != 2)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, leftIndex, out var left)
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, rightIndex, out var right))
            return false;
        sql = $"({left} {op} {right})";
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonAggregate(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor);
        var parameters = method.GetParameters();
        if (parameters.Length == 0 || callOperands.Length != parameters.Length + 1)
            return false;
        var parts = new string[parameters.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[i + 1], out parts[i]))
                return false;
        }
        sql = $"{method.Name}({string.Join(", ", parts)})";
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonPathTz(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int documentIndex, int pathIndex, int variablesIndex, int silentIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor, method.Name);
        if (method.GetParameters().Length != 4)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, documentIndex, out var document)
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, pathIndex, out var path)
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, variablesIndex, out var variables))
            return false;
        var silentOperandIndex = silentIndex;
        var silentOperand = operations[silentIndex];
        if (silentOperand.NodeType == ExpressionType.Convert
            && silentOperand.OperatorMethod is null
            && silentOperand.ConversionSourceType == typeof(bool)
            && silentOperand.ResultType == typeof(bool?)
            && silentOperand.ChildIndex is int silentChild
            && (uint)silentChild < (uint)operations.Length
            && operations[silentChild] is { NodeType: ExpressionType.Constant, ResultType: var childType }
            && childType == typeof(bool)
            && operations[silentChild].Operand is { Kind: IrOperandKind.Literal, LiteralValue: bool })
            silentOperandIndex = silentChild;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, silentOperandIndex, out var silent))
            return false;
        sql = $"{method.Name}({visitor.Kw("cast(")}{document}{visitor.Kw(" as jsonb), cast(")}{path}{visitor.Kw(" as jsonpath), cast(")}{variables}{visitor.Kw(" as jsonb), ")}{silent})";
        return true;
    }

    private static bool TryRenderDecodedSqlServerTextJson(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        TextJsonSqlTranslator.RequireSupport(visitor);
        var parameters = method.GetParameters();
        if (parameters.Length == 0 || callOperands.Length != parameters.Length + 1)
            return false;
        if (validateOnly)
            return true;
        var rendered = new string[parameters.Length];
        for (var i = 0; i < rendered.Length; i++)
        {
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                return false;
        }
        sql = method.Name == nameof(SqlServerFunctions.isjson)
            ? visitor.Dialect.MakeIsJson(rendered[0], visitor.IsPredicateContext)
            : visitor.Dialect.MakeTextJsonFunction(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedSqlServerXml(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        var name = method.Name switch
        {
            nameof(SqlServerFunctions.xml_value) => "value",
            nameof(SqlServerFunctions.xml_query) => "query",
            nameof(SqlServerFunctions.xml_exist) => "exist",
            _ => null,
        };
        if (name is null)
            return false;
        if (visitor.Dialect.XmlFunctions is not { } xmlFunctions)
            throw new NotSupportedException("The XML data-type methods (value/query/exist) are not supported by this provider.");
        if (!xmlFunctions.Supports(name))
            throw new NotSupportedException($"The XML data-type method {name} is not supported by this provider.");
        var expected = name == "value" ? 3 : 2;
        if (method.GetParameters().Length != expected || callOperands.Length != expected + 1)
            throw new NotSupportedException($"The {name} XML data-type method requires {expected} arguments.");
        if (validateOnly)
        {
            for (var i = 1; i < expected; i++)
                if (operations[callOperands[i + 1]].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string })
                    throw new NotSupportedException($"The {name} XML data-type method requires constant string arguments (T-SQL accepts only literals).");
            return true;
        }
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[1], out var operand))
            return false;
        var rendered = new string[expected - 1];
        for (var i = 1; i < expected; i++)
        {
            if (operations[callOperands[i + 1]].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string literal })
                throw new NotSupportedException($"The {name} XML data-type method requires constant string arguments (T-SQL accepts only literals).");
            rendered[i - 1] = visitor.RenderStringLiteral(literal);
        }
        sql = xmlFunctions.Render(name, operand, rendered);
        var booleanResult = method.ReturnType == typeof(bool)
            || method.IsGenericMethod && method.GetGenericArguments() is [var xmlType] && xmlType == typeof(bool);
        if (visitor.IsPredicateContext && booleanResult)
            sql = visitor.Dialect.MakeBooleanValuePredicate(sql);
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonAccess(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int documentIndex, int keyIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor);
        var operatorSql = method.Name switch
        {
            nameof(PostgresFunctions.json_get) => "->",
            nameof(PostgresFunctions.json_get_text) => "->>",
            nameof(PostgresFunctions.json_get_path) => "#>",
            nameof(PostgresFunctions.json_get_path_text) => "#>>",
            _ => null,
        };
        if (operatorSql is null)
            return false;
        var isPath = method.Name is nameof(PostgresFunctions.json_get_path)
            or nameof(PostgresFunctions.json_get_path_text);
        var isInteger = !isPath && operations[keyIndex].ResultType == typeof(int);
        var castType = isPath ? "text[]" : isInteger ? "integer" : "text";
        if (validateOnly)
        {
            using var validation = visitor.Clone();
            var before = validation.Params.Count;
            try
            {
                return TryRenderDecodedPostgresJsonAccess(validation, analysis, operations, method,
                    documentIndex, keyIndex, out sql, validateOnly: false);
            }
            finally
            {
                if (validation.Params.Count > before)
                    validation.Params.RemoveRange(before, validation.Params.Count - before);
            }
        }
        if (!TryRenderDecodedPostgresJsonAccessDocument(visitor, analysis, operations, documentIndex, out var document)
            || !TryRenderDecodedPostgresJsonAccessKey(visitor, analysis, operations, keyIndex, isPath, isInteger, out var key))
            return false;
        sql = $"({document} {operatorSql} {visitor.Kw("cast(")}{key}{visitor.Kw(" as ")}{castType}))";
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonAccessDocument(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int documentIndex, out string document)
    {
        document = "";
        var effectiveIndex = documentIndex;
        while (operations[effectiveIndex].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operations[effectiveIndex].OperatorMethod is null
            && operations[effectiveIndex].ResultType == typeof(object)
            && operations[effectiveIndex].ChildIndex is int boxed
            && (uint)boxed < (uint)operations.Length)
            effectiveIndex = boxed;
        var documentOperation = operations[effectiveIndex];
        if (documentOperation.NodeType == ExpressionType.Constant
            && documentOperation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: var literal })
        {
            string inner;
            if (literal is string text)
                inner = visitor.RenderStringLiteral(text, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.JsonDocument);
            else if (literal is null)
                inner = visitor.Kw("null");
            else if (!TryRenderPureOperand(visitor, operations, documentOperation, out inner))
                return false;
            document = visitor.Kw("cast(") + inner + visitor.Kw(" as jsonb)");
            return true;
        }
        if (documentOperation.Operand.Kind == IrOperandKind.Column)
            return TryRenderPureOperand(visitor, operations, documentOperation, out document);
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, effectiveIndex, out var rendered))
            return false;
        var rawClientValue = documentOperation.Operand.Kind is IrOperandKind.CaptureSlot or IrOperandKind.PositionalParameter
            || documentOperation.NodeType == ExpressionType.NewArrayInit;
        document = rawClientValue
            ? visitor.Kw("cast(") + rendered + visitor.Kw(" as jsonb)")
            : rendered;
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonAccessKey(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int keyIndex, bool isPath, bool isInteger, out string key)
    {
        key = "";
        var keyOperation = operations[keyIndex];
        if (!isPath)
        {
            if (isInteger)
            {
                if (keyOperation.NodeType == ExpressionType.Constant
                    && keyOperation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: int index })
                {
                    key = Convert.ToString(index, CultureInfo.InvariantCulture);
                    return true;
                }
                return TryRenderDecodedScalarCaptureParameter(visitor, analysis, operations, keyIndex, out key)
                    || TryRenderPureOperand(visitor, operations, keyOperation, out key)
                    || TryRenderDecodedStringConstructorCount(visitor, analysis, operations, keyIndex, out key);
            }
            if (keyOperation.NodeType == ExpressionType.Constant
                && keyOperation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: var literal }
                && (literal is string || literal is null))
            {
                key = literal is string text
                    ? visitor.RenderStringLiteral(text, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.JsonKey)
                    : visitor.Kw("null");
                return true;
            }
            return TryRenderDecodedScalarCaptureParameter(visitor, analysis, operations, keyIndex, out key)
                || TryRenderPureOperand(visitor, operations, keyOperation, out key)
                || TryRenderDecodedStringConstructorCount(visitor, analysis, operations, keyIndex, out key);
        }
        if (keyOperation.NodeType == ExpressionType.NewArrayInit && keyOperation.ArrayElements is { Length: > 0 } elements)
        {
            var parts = new string[elements.Length];
            var nullable = false;
            for (var i = 0; i < elements.Length; i++)
            {
                var element = operations[elements[i]];
                if (element.NodeType != ExpressionType.Constant
                    || element.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: var item }
                    || (item is not string && item is not null))
                {
                    nullable = true;
                    break;
                }
                parts[i] = item is string text
                    ? visitor.RenderStringLiteral(text, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.JsonPathElement)
                    : visitor.Kw("null");
            }
            if (!nullable)
            {
                key = $"array[{string.Join(", ", parts)}]";
                return true;
            }
        }
        return TryRenderDecodedArrayParameter(visitor, analysis, operations, keyIndex, out key);
    }

    private static bool TryRenderDecodedPositionalParameter(BaseExpressionVisitor visitor, IrOperand operand, out string sql)
    {
        sql = "";
        if (operand is not { Kind: IrOperandKind.PositionalParameter, PositionalIndex: >= 0 } positional)
            return false;
        using var target = visitor.Clone();
        NormSqlTranslator.EmitPositionalParameter(target, positional.PositionalIndex);
        sql = target.ToString();
        return true;
    }

    // A static field or property operand follows the legacy member translator: the member value is
    // evaluated once at emission and bound as a parameter named after the member. The validation pass
    // returns success without running the getter, so no user code runs there; every supported static
    // member remains renderable in the emission pass.
    private static bool TryRenderDecodedStaticMember(BaseExpressionVisitor visitor, IrOperation operation,
        out string sql, bool emit = true)
    {
        sql = "";
        if (operation.NodeType != ExpressionType.MemberAccess
            || operation.Operand is not { Kind: IrOperandKind.StaticMember, Member: { } member }
            || member is not (FieldInfo or PropertyInfo)
            || (member is PropertyInfo property && IsScalarMember(property) && property.GetMethod?.IsStatic == true))
            return false;
        if (!emit)
            return true;
        if (member.DeclaringType == typeof(string) && member.Name == nameof(string.Empty))
        {
            sql = visitor.Dialect.EmptyString;
            return true;
        }
        Expression source;
        try
        {
            source = member is FieldInfo field
                ? Expression.Field(null, field)
                : Expression.Property(null, (PropertyInfo)member);
        }
        catch (ArgumentException)
        {
            return false;
        }
        using var target = visitor.Clone();
        var value = ValueExpressionAccessor.Evaluate(source, target.QueryProvider, target.Logger);
        var name = target.Options.ParameterNamePrefix + member.Name;
        var captured = target.TryAddCapturedParameter(name, value, source);
        target.EmitParameter(captured);
        sql = target.ToString();
        return true;
    }

    private static bool TryRenderDecodedScalarCaptureParameter(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql, ParameterTypeInfo? typeInfo = null)
    {
        sql = "";
        var operand = operations[operandIndex];
        if (operand.Operand is not { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            || (uint)slot >= (uint)analysis.Captures.Length
            || (uint)slot >= (uint)analysis.SlotSources.Length)
            return false;
        using var captureVisitor = visitor.Clone();
        if (typeInfo is { } info)
            captureVisitor.ParameterTypeContext = info;
        new Operand(operand.ResultType, null, null, null, slot).Emit(captureVisitor, analysis);
        sql = captureVisitor.ToString();
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonExtractPath(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int documentIndex, int pathIndex, out string sql)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor, method.Name);
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, documentIndex, out var document)
            || !TryRenderDecodedArrayParameter(visitor, analysis, operations, pathIndex, out var path))
            return false;
        var documentType = method.Name.StartsWith("jsonb_", StringComparison.Ordinal) ? "jsonb" : "json";
        sql = $"{method.Name}({visitor.Kw("cast(")}{document}{visitor.Kw(" as ")}{documentType}{visitor.Kw("), variadic cast(")}{path}{visitor.Kw(" as text[]))")}";
        return true;
    }

    private static bool TryRenderDecodedStringJoin(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation call, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (call.Symbol is not MethodInfo { DeclaringType: var owner, Name: nameof(string.Join), IsStatic: true } method
            || owner != typeof(string) || call.HasCallReceiver
            || call.CallOperands is not [var separatorIndex, var arrayIndex])
            return false;
        var parameters = method.GetParameters();
        if (parameters.Length != 2 || parameters[0].ParameterType != typeof(string)
            || parameters[1].ParameterType != typeof(string[])
            || operations[separatorIndex].ResultType != typeof(string)
            || operations[arrayIndex].ResultType != typeof(string[])
            || (!ReferencesDecodedLambdaParameter(operations, separatorIndex)
                && !ReferencesDecodedLambdaParameter(operations, arrayIndex))
            || !visitor.Dialect.SupportsArrays)
            return false;
        if (validateOnly)
        {
            return TryReadDecodedSplitShape(operations, arrayIndex,
                    out _, out var separatorSplitIndex, out var separatorIsChar)
                && (!separatorIsChar || TryReadDecodedSplitSeparatorText(operations[separatorSplitIndex], out _));
        }
        if (!TryRenderDecodedPostgresSplitArrayOperand(visitor, analysis, operations, arrayIndex, out var array)
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, separatorIndex, out var separator))
            return false;
        sql = $"array_to_string({array}, {separator})";
        return true;
    }

    private static bool ReferencesDecodedLambdaParameter(IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        switch (operation.Operand.Kind)
        {
            case IrOperandKind.Column:
            case IrOperandKind.EntitySource:
            case IrOperandKind.NavigationAlias:
            case IrOperandKind.LambdaParameter:
                return true;
            case IrOperandKind.CaptureSlot:
            case IrOperandKind.Literal:
            case IrOperandKind.StaticMember:
            case IrOperandKind.PositionalParameter:
                return false;
        }
        if (operation.ChildIndex is int child && ReferencesDecodedLambdaParameter(operations, child))
            return true;
        if (operation.RightChildIndex is int right && ReferencesDecodedLambdaParameter(operations, right))
            return true;
        if (operation.CallOperands is { } callOperands)
            foreach (var argument in callOperands)
                if (ReferencesDecodedLambdaParameter(operations, argument))
                    return true;
        if (operation.ConstructorOperands is { } constructorOperands)
            foreach (var argument in constructorOperands)
                if (ReferencesDecodedLambdaParameter(operations, argument))
                    return true;
        if (operation.ArrayElements is { } elements)
            foreach (var element in elements)
                if (ReferencesDecodedLambdaParameter(operations, element))
                    return true;
        return operation.LookupKeyIndex is int key && ReferencesDecodedLambdaParameter(operations, key);
    }

    private static bool TryReadDecodedSplitShape(IrOperation[] operations, int operandIndex,
        out int receiverIndex, out int separatorIndex, out bool separatorIsChar)
    {
        receiverIndex = -1;
        separatorIndex = -1;
        separatorIsChar = false;
        var call = operations[operandIndex];
        if (call.NodeType != ExpressionType.Call || !call.HasCallReceiver
            || call.Symbol is not MethodInfo { DeclaringType: var owner, Name: nameof(string.Split) }
            || owner != typeof(string)
            || call.CallOperands is not { Length: 2 or 3 } arguments)
            return false;
        if (operations[arguments[0]].ResultType != typeof(string))
            return false;
        if (arguments.Length == 3
            && (operations[arguments[2]].Operand is not
                    { Kind: IrOperandKind.Literal, LiteralValue: StringSplitOptions options }
                || options != StringSplitOptions.None))
            return false;
        var candidateIndex = arguments[1];
        var candidate = operations[candidateIndex];
        if (candidate.NodeType == ExpressionType.NewArrayInit)
        {
            if (candidate.ArrayElements is not [var single])
                return false;
            candidateIndex = single;
            candidate = operations[single];
        }
        if (candidate.ResultType != typeof(char) && candidate.ResultType != typeof(string))
            return false;
        receiverIndex = arguments[0];
        separatorIndex = candidateIndex;
        separatorIsChar = candidate.ResultType == typeof(char);
        return true;
    }

    private static bool TryReadDecodedSplitSeparatorText(IrOperation operation, out string separator)
    {
        separator = "";
        if (operation.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: var value })
            return false;
        switch (value)
        {
            case string text:
                separator = text;
                return true;
            case char character:
                separator = character.ToString();
                return true;
            default:
                return false;
        }
    }

    private static bool TryRenderDecodedPostgresSplitArrayOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        if (!visitor.Dialect.SupportsArrays
            || !TryReadDecodedSplitShape(operations, operandIndex,
                out var receiverIndex, out var separatorIndex, out var separatorIsChar)
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, receiverIndex, out var value))
            return false;
        string separator;
        if (separatorIsChar)
        {
            if (!TryReadDecodedSplitSeparatorText(operations[separatorIndex], out var separatorText))
                return false;
            separator = visitor.RenderStringLiteral(separatorText);
        }
        else if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, separatorIndex, out separator))
            return false;
        sql = $"string_to_array({value}, {separator})";
        return true;
    }

    private static bool TryRenderDecodedClickHouseSplitArrayOperand(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        if (visitor.Dialect.StringSplit is not { } stringSplit
            || !TryReadDecodedSplitShape(operations, operandIndex,
                out var receiverIndex, out var separatorIndex, out _)
            || !TryReadDecodedSplitSeparatorText(operations[separatorIndex], out var separator)
            || separator.Length != 1
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, receiverIndex, out var value))
            return false;
        sql = stringSplit.Render(visitor.RenderStringLiteral(separator), value);
        return true;
    }

    private static bool TryRenderDecodedArrayParameter(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int arrayIndex, out string sql)
    {
        sql = "";
        var arrayOperation = operations[arrayIndex];
        if (TryRenderDecodedPositionalParameter(visitor, arrayOperation.Operand, out sql))
            return true;
        if (arrayOperation.NodeType == ExpressionType.Call
            && arrayOperation.Symbol is MethodInfo { DeclaringType: var splitOwner, Name: nameof(string.Split) }
            && splitOwner == typeof(string)
            && TryRenderDecodedPostgresSplitArrayOperand(visitor, analysis, operations, arrayIndex, out sql))
            return true;
        if (arrayOperation.Operand is { Kind: IrOperandKind.Column })
            return TryRenderDecodedString(visitor, operations, arrayOperation, false, out sql, arrayOperation.ResultType);
        if (arrayOperation.Symbol is MethodInfo { DeclaringType: var columnMarkerOwner, Name: nameof(SqlFunctions.Column) } columnMarkerMethod
            && columnMarkerOwner == typeof(SqlFunctions)
            && TryRenderDecodedColumnMarker(visitor, operations, arrayOperation, out sql))
            return true;
        if (arrayOperation.NodeType == ExpressionType.NewArrayInit
            && arrayOperation.ArrayElements is { } elements
            && arrayOperation.ResultType.GetElementType() == typeof(string))
        {
            var pathValues = new string?[elements.Length];
            for (var i = 0; i < elements.Length; i++)
            {
                var element = operations[elements[i]];
                if (element.NodeType != ExpressionType.Constant
                    || element.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: var item }
                    || (item is not string && item is not null))
                    return false;
                pathValues[i] = item as string;
            }
            using var pathVisitor = visitor.Clone();
            pathVisitor.EmitPreparedFoldedParameter(pathValues, stable: false, source: null);
            sql = pathVisitor.ToString();
            return true;
        }
        if (arrayOperation.NodeType == ExpressionType.NewArrayInit
            && arrayOperation.ArrayElements is { } literalElements
            && arrayOperation.ResultType.IsArray && arrayOperation.ResultType.GetArrayRank() == 1
            && arrayOperation.ResultType.GetElementType() is { } literalElementType
            && literalElementType != typeof(string))
        {
            var folded = System.Array.CreateInstance(literalElementType, literalElements.Length);
            for (var i = 0; i < literalElements.Length; i++)
            {
                if (!TryReadDecodedConstantLiteral(operations, literalElements[i], out var literal))
                    return false;
                if (literal is null)
                {
                    if (literalElementType.IsValueType && Nullable.GetUnderlyingType(literalElementType) is null)
                        return false;
                    continue;
                }
                try
                {
                    var targetType = Nullable.GetUnderlyingType(literalElementType) ?? literalElementType;
                    folded.SetValue(Convert.ChangeType(literal, targetType, CultureInfo.InvariantCulture), i);
                }
                catch (Exception)
                {
                    return false;
                }
            }
            using var literalVisitor = visitor.Clone();
            var literalName = literalVisitor.ParameterProvider.GetParamName();
            var literalParameter = new Parameter(literalName, folded)
            {
                Source = ParameterSource.TryCreate(Expression.Constant(folded, arrayOperation.ResultType))
            };
            literalVisitor.Params.Add(literalParameter);
            literalVisitor.EmitParameter(literalParameter);
            sql = literalVisitor.ToString();
            return true;
        }
        if (arrayOperation.Operand is not { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            || (uint)slot >= (uint)analysis.Captures.Length
            || (uint)slot >= (uint)(analysis.Result?.Slots.Length ?? analysis.SlotSources.Length))
            return false;
        var slotSource = analysis.Result is { } result && (uint)slot < (uint)result.Slots.Length
            ? result.TryCreateSlotSource(slot)
            : ParameterSource.TryCreate(analysis.SlotSources[slot]);
        var values = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
        var capturedValue = values.ReadSlot(analysis, slot, visitor.QueryProvider);
        if (capturedValue is not System.Collections.IEnumerable)
            return false;
        using var capturedVisitor = visitor.Clone();
        var name = capturedVisitor.ParameterProvider.GetParamName();
        var parameter = new Parameter(name, capturedValue) { Source = slotSource };
        capturedVisitor.Params.Add(parameter);
        capturedVisitor.EmitParameter(parameter);
        sql = capturedVisitor.ToString();
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonbSetInsert(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor);
        var parameters = method.GetParameters();
        if (parameters.Length is not (3 or 4) || callOperands.Length != parameters.Length + 1)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[1], out var document)
            || !TryRenderDecodedArrayParameter(visitor, analysis, operations, callOperands[2], out var path))
            return false;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[3], out var value))
            return false;
        if (parameters.Length == 3)
        {
            sql = $"{method.Name}({document}, {path}, {value})";
            return true;
        }
        var flagIndex = callOperands[4];
        var flag = operations[flagIndex];
        if (flag.NodeType == ExpressionType.Convert
            && flag.OperatorMethod is null
            && flag.ConversionSourceType == typeof(bool)
            && flag.ResultType == typeof(bool?)
            && flag.ChildIndex is int flagChild
            && (uint)flagChild < (uint)operations.Length
            && operations[flagChild] is { NodeType: ExpressionType.Constant, ResultType: var childType }
            && childType == typeof(bool)
            && operations[flagChild].Operand is { Kind: IrOperandKind.Literal, LiteralValue: bool })
        {
            flagIndex = flagChild;
            flag = operations[flagChild];
        }
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, flagIndex, out var flagSql))
            return false;
        sql = $"{method.Name}({document}, {path}, {value}, {flagSql})";
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonbSetLax(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int documentIndex, int pathIndex, int valueIndex, int createIndex,
        int treatmentIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor, method.Name);
        if (method.GetParameters().Length != 5)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, documentIndex, out var document)
            || !TryRenderDecodedArrayParameter(visitor, analysis, operations, pathIndex, out var path))
            return false;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, valueIndex, out var value))
            return false;
        var createFlagIndex = createIndex;
        var createFlag = operations[createIndex];
        if (createFlag.NodeType == ExpressionType.Convert
            && createFlag.OperatorMethod is null
            && createFlag.ConversionSourceType == typeof(bool)
            && createFlag.ResultType == typeof(bool?)
            && createFlag.ChildIndex is int createChild
            && (uint)createChild < (uint)operations.Length
            && operations[createChild] is { NodeType: ExpressionType.Constant, ResultType: var childType }
            && childType == typeof(bool)
            && operations[createChild].Operand is { Kind: IrOperandKind.Literal, LiteralValue: bool })
        {
            createFlagIndex = createChild;
            createFlag = operations[createChild];
        }
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, createFlagIndex, out var create)
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, treatmentIndex, out var treatment))
            return false;
        sql = string.Concat(
            "jsonb_set_lax(", visitor.Kw("cast("), document, visitor.Kw(" as jsonb), cast("),
            path, visitor.Kw(" as text[]), cast("), value, visitor.Kw(" as jsonb), "),
            create, ", ", treatment, ")");
        return true;
    }

    private static bool TryRenderDecodedClickHouseJsonExtractPlain(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int leftIndex, int rightIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonExtractSqlTranslator.RequireSupport(visitor);
        if (method.GetParameters().Length != 2)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, leftIndex, out var left)
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, rightIndex, out var right))
            return false;
        sql = visitor.Dialect.MakeJsonExtract(method.Name, [left, right]);
        return true;
    }

    private static bool TryRenderDecodedClickHouseJsonExtractArgs(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonExtractSqlTranslator.RequireSupport(visitor);
        var parameters = method.GetParameters();
        if (parameters.Length is < 1 or > 3 || callOperands.Length != parameters.Length + 1)
            return false;
        var valueType = method.Name == nameof(ClickHouseFunctions.json_extract_keys_and_values)
            ? method.GetGenericArguments()[0]
            : null;
        if (valueType is not null && Nullable.GetUnderlyingType(valueType) is not null)
            throw new NotSupportedException(
                "The JSONExtractKeysAndValues value type must be a non-nullable ClickHouse type.");
        if (validateOnly)
            return true;
        var rendered = new string[parameters.Length + (valueType is null ? 0 : 1)];
        for (var i = 0; i < parameters.Length; i++)
        {
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                return false;
        }
        if (valueType is not null)
            rendered[^1] = $"'{visitor.Dialect.MakeTypeName(valueType)}'";
        sql = visitor.Dialect.MakeJsonExtract(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedClickHouseJsonExtractPath(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int leftIndex, int rightIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonExtractSqlTranslator.RequireSupport(visitor, jsonPath: true);
        if (method.GetParameters().Length != 2)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, leftIndex, out var left)
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, rightIndex, out var right))
            return false;
        sql = visitor.Dialect.MakeJsonExtract(method.Name, [left, right]);
        return true;
    }

    private static bool TryRenderDecodedClickHouseJsonExtractCheck(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int argumentIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonExtractSqlTranslator.RequireSupport(visitor);
        if (method.GetParameters().Length != 1)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, argumentIndex, out var value))
            return false;
        sql = visitor.Dialect.MakeJsonExtract(method.Name, [value]);
        return true;
    }

    private static bool TryRenderDecodedClickHouseNativeJson(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int argumentIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonExtractSqlTranslator.RequireSupport(visitor, nativeJson: true);
        if (method.GetParameters().Length != 1)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, argumentIndex, out var value))
            return false;
        sql = visitor.Dialect.MakeJsonExtract(method.Name, [value]);
        return true;
    }

    private static bool TryRenderDecodedClickHouseDictionary(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        DictionarySqlTranslator.RequireSupport(visitor);
        var parameters = method.GetParameters();
        if (parameters.Length is < 2 or > 4 || callOperands.Length != parameters.Length + 1)
            return false;
        if (validateOnly)
            return true;
        var rendered = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                return false;
        }
        sql = visitor.Dialect.MakeDictionaryFunction(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedClickHouseRegion(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        DictionarySqlTranslator.RequireSupport(visitor);
        var parameters = method.GetParameters();
        if (parameters.Length is < 1 or > 3 || callOperands.Length != parameters.Length + 1)
            return false;
        if (validateOnly)
            return true;
        var numericArguments = method.Name == nameof(ClickHouseFunctions.region_in) ? 2 : 1;
        var rendered = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[i + 1], out var argument))
                return false;
            rendered[i] = i < numericArguments ? $"toUInt32({argument})" : argument;
        }
        sql = visitor.Dialect.MakeDictionaryFunction(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedPostgresArrayOperator(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int leftIndex, int rightIndex, out string sql)
    {
        sql = "";
        ArraySqlTranslator.RequireArraySupport(visitor);
        var operatorSql = method.Name switch
        {
            nameof(PostgresFunctions.array_contains) => "@>",
            nameof(PostgresFunctions.array_contained_by) => "<@",
            nameof(PostgresFunctions.array_overlaps) => "&&",
            nameof(PostgresFunctions.array_concat) => "||",
            _ => null,
        };
        if (operatorSql is null || method.GetParameters().Length != 2
            || !TryRenderDecodedArrayParameter(visitor, analysis, operations, leftIndex, out var left)
            || !TryRenderDecodedArrayParameter(visitor, analysis, operations, rightIndex, out var right))
            return false;
        sql = $"({left} {operatorSql} {right})";
        return true;
    }

    private static bool TryRenderDecodedClickHouseArrayFunction(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql,
        bool validateOnly = false, bool emit = true)
    {
        sql = "";
        var sqlName = method.Name switch
        {
            nameof(ClickHouseFunctions.length) => "length",
            nameof(ClickHouseFunctions.has) => "has",
            nameof(ClickHouseFunctions.index_of) => "indexOf",
            nameof(ClickHouseFunctions.has_any) => "hasAny",
            nameof(ClickHouseFunctions.has_all) => "hasAll",
            nameof(ClickHouseFunctions.starts_with) => "startsWith",
            nameof(ClickHouseFunctions.ends_with) => "endsWith",
            nameof(ClickHouseFunctions.has_substr) => "hasSubstr",
            nameof(ClickHouseFunctions.array_distinct) => "arrayDistinct",
            nameof(ClickHouseFunctions.array_avg) => "arrayAvg",
            nameof(ClickHouseFunctions.array_sum) => "arraySum",
            nameof(ClickHouseFunctions.array_min) => "arrayMin",
            nameof(ClickHouseFunctions.array_max) => "arrayMax",
            nameof(ClickHouseFunctions.array_product) => "arrayProduct",
            nameof(ClickHouseFunctions.count_equal) => "countEqual",
            nameof(ClickHouseFunctions.array_sort) => "arraySort",
            nameof(ClickHouseFunctions.array_reverse) => "arrayReverse",
            nameof(ClickHouseFunctions.array_join) => "arrayJoin",
            nameof(ClickHouseFunctions.array_string_concat) => "arrayStringConcat",
            nameof(ClickHouseFunctions.split_by_char) => "splitByChar",
            nameof(ClickHouseFunctions.range) => "range",
            nameof(ClickHouseFunctions.array_enumerate) => "arrayEnumerate",
            nameof(ClickHouseFunctions.array_cum_sum) => "arrayCumSum",
            nameof(ClickHouseFunctions.array_slice) => "arraySlice",
            nameof(ClickHouseFunctions.array_push_back) => "arrayPushBack",
            nameof(ClickHouseFunctions.array_element) => "arrayElement",
            nameof(ClickHouseFunctions.array_enumerate_dense) => "arrayEnumerateDense",
            nameof(ClickHouseFunctions.array_zip) => "arrayZip",
            nameof(ClickHouseFunctions.array_difference) => "arrayDifference",
            nameof(ClickHouseFunctions.array_compact) => "arrayCompact",
            nameof(ClickHouseFunctions.array_pop_back) => "arrayPopBack",
            nameof(ClickHouseFunctions.array_pop_front) => "arrayPopFront",
            nameof(ClickHouseFunctions.array_push_front) => "arrayPushFront",
            nameof(ClickHouseFunctions.array_resize) => "arrayResize",
            nameof(ClickHouseFunctions.array_rotate_left) => "arrayRotateLeft",
            nameof(ClickHouseFunctions.array_rotate_right) => "arrayRotateRight",
            nameof(ClickHouseFunctions.array_reverse_sort) => "arrayReverseSort",
            nameof(ClickHouseFunctions.array_shingles) => "arrayShingles",
            nameof(ClickHouseFunctions.array_with_constant) => "arrayWithConstant",
            nameof(ClickHouseFunctions.array_jaccard_index) => "arrayJaccardIndex",
            nameof(ClickHouseFunctions.array_similarity) => "arraySimilarity",
            nameof(ClickHouseFunctions.array_shift_left) => "arrayShiftLeft",
            nameof(ClickHouseFunctions.array_shift_right) => "arrayShiftRight",
            nameof(ClickHouseFunctions.array_random_sample) => "arrayRandomSample",
            nameof(ClickHouseFunctions.array_partial_sort) => "arrayPartialSort",
            nameof(ClickHouseFunctions.array_remove) => "array_remove",
            nameof(ClickHouseFunctions.array_top_k) => "array_top_k",
            nameof(ClickHouseFunctions.array_bottom_k) => "array_bottom_k",
            nameof(ClickHouseFunctions.array_transpose) => "array_transpose",
            nameof(ClickHouseFunctions.array_cum_sum_non_negative) => "arrayCumSumNonNegative",
            _ => null,
        };
        if (sqlName is null)
            return false;
        if (method.Name is nameof(ClickHouseFunctions.array_sum)
            or nameof(ClickHouseFunctions.array_difference)
            or nameof(ClickHouseFunctions.array_cum_sum_non_negative))
            ArraySqlTranslator.RequireIntegralElement(method, method.Name,
                allowUnsigned64: method.Name == nameof(ClickHouseFunctions.array_difference));
        if (method.Name == nameof(ClickHouseFunctions.array_join))
            ArraySqlTranslator.RequireArrayJoin(visitor);
        else
            ArraySqlTranslator.RequireArrayFunctions(visitor);
        var parameters = method.GetParameters();
        var suppliedArguments = callOperands.Length - 1;
        var optionalDelimiter = method.Name == nameof(ClickHouseFunctions.array_string_concat);
        if (optionalDelimiter
            ? parameters.Length != 2 || suppliedArguments is < 1 or > 2
            : parameters.Length is < 1 or > 4 || suppliedArguments != parameters.Length)
            return false;
        var renderCount = parameters.Length;
        if (optionalDelimiter && (suppliedArguments == 1
            || operations[callOperands[2]].Operand is { Kind: IrOperandKind.Literal, LiteralValue: null }))
            renderCount = 1;
        if (validateOnly)
        {
            using var validation = visitor.Clone();
            var before = validation.Params.Count;
            try
            {
                return TryRenderDecodedClickHouseArrayFunction(validation, analysis, operations, method,
                    callOperands, out sql, validateOnly: false, emit: false);
            }
            finally
            {
                if (validation.Params.Count > before)
                    validation.Params.RemoveRange(before, validation.Params.Count - before);
            }
        }
        var rendered = new string[renderCount];
        for (var i = 0; i < renderCount; i++)
        {
            if (parameters[i].ParameterType.IsArray)
            {
                if (!TryRenderDecodedClickHouseArrayArgument(visitor, analysis, operations, callOperands[i + 1], out rendered[i], emit))
                    return false;
            }
            else
            {
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[i + 1], out rendered[i], emit))
                    return false;
            }
        }
        string? versionGapCall = null;
        if (method.Name == nameof(ClickHouseFunctions.array_remove) && rendered.Length == 2)
        {
            var x = ArraySqlTranslator.FreshLambdaName("_x", rendered);
            versionGapCall = $"arrayFilter({x} -> not coalesce({x} = {rendered[1]}, isNull({x}) AND isNull({rendered[1]})), {rendered[0]})";
        }
        else if (method.Name == nameof(ClickHouseFunctions.array_top_k) && rendered.Length == 2)
        {
            var x = ArraySqlTranslator.FreshLambdaName("_x", rendered);
            versionGapCall = $"arraySlice(arrayReverseSort(arrayFilter({x} -> isNotNull({x}), {rendered[0]})), 1, {rendered[1]})";
        }
        else if (method.Name == nameof(ClickHouseFunctions.array_bottom_k) && rendered.Length == 2)
        {
            var x = ArraySqlTranslator.FreshLambdaName("_x", rendered);
            versionGapCall = $"arraySlice(arraySort(arrayFilter({x} -> isNotNull({x}), {rendered[0]})), 1, {rendered[1]})";
        }
        else if (method.Name == nameof(ClickHouseFunctions.array_transpose) && rendered.Length == 1)
        {
            var index = ArraySqlTranslator.FreshLambdaName("_i", rendered);
            var row = ArraySqlTranslator.FreshLambdaName("_r", [rendered[0], index]);
            versionGapCall = $"arrayMap({index} -> arrayMap({row} -> {row}[{index}], ({rendered[0]})), "
                + $"range(1, length(({rendered[0]})[1]) + 1))";
        }
        var call = versionGapCall ?? (method.Name == nameof(ClickHouseFunctions.array_partial_sort) && rendered.Length == 2
            ? $"arrayPartialSort({rendered[1]}, {rendered[0]})"
            : $"{sqlName}({string.Join(", ", rendered)})");
        var processed = visitor.Dialect.MakeArrayFunction(versionGapCall is not null ? method.Name : sqlName, call);
        sql = visitor.Dialect.MakeArrayResult(method.Name, processed, method.ReturnType);
        return true;
    }

    private static bool TryRenderDecodedClickHouseArrayArgument(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql, bool emit = true)
    {
        if (TryRenderDecodedArrayParameter(visitor, analysis, operations, operandIndex, out sql))
            return true;
        var operation = operations[operandIndex];
        if (operation.Operand is { Kind: IrOperandKind.Column })
            return TryRenderDecodedString(visitor, operations, operation, false, out sql, operation.ResultType);
        if (operation.NodeType == ExpressionType.Call
            && operation.Symbol is MethodInfo { DeclaringType: var splitOwner, Name: nameof(string.Split) }
            && splitOwner == typeof(string)
            && TryRenderDecodedClickHouseSplitArrayOperand(visitor, analysis, operations, operandIndex, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.Symbol is MethodInfo nestedMethod
            && nestedMethod.DeclaringType == typeof(ClickHouseFunctions)
            && nestedMethod.ReturnType.IsArray
            && operation.CallOperands is { Length: >= 2 and <= 5 } nestedOperands)
        {
            if (nestedMethod.Name is nameof(ClickHouseFunctions.map_filter)
                or nameof(ClickHouseFunctions.map_apply) or nameof(ClickHouseFunctions.map_all)
                or nameof(ClickHouseFunctions.map_exists))
                return TryRenderDecodedClickHouseMapLambda(visitor, analysis, operations, nestedMethod,
                    nestedOperands, out sql);
            if (IsDecodedClickHouseHigherOrderArrayMethod(nestedMethod))
                return TryRenderDecodedClickHouseHigherOrderArray(visitor, analysis, operations, nestedMethod,
                    nestedOperands, out sql);
            return TryRenderDecodedClickHouseArrayFunction(visitor, analysis, operations, nestedMethod, nestedOperands,
                out sql, emit: emit);
        }
        sql = "";
        return false;
    }

    private static bool TryRenderDecodedPostgresGuardedArrayFunction(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, MethodInfo method, int arrayIndex, out string sql)
    {
        sql = "";
        ArraySqlTranslator.RequireArraySupport(visitor);
        if (!visitor.Dialect.SupportsArrayFunction(method.Name))
            throw new NotSupportedException($"The PostgreSQL function '{method.Name}' is not supported by this provider.");
        if (method.GetParameters().Length != 1
            || !TryRenderDecodedArrayParameter(visitor, analysis, operations, arrayIndex, out var array))
            return false;
        sql = $"{method.Name}({array})";
        return true;
    }

    private static bool TryRenderDecodedPostgresArrayElement(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (!visitor.Dialect.SupportsArrays)
            throw new NotSupportedException("array_element requires PostgreSQL array subscripting.");
        ArraySqlTranslator.RequireArraySupport(visitor);
        var parameters = method.GetParameters();
        var isExtension = method.DeclaringType == typeof(PostgresArrayElementExtensions);
        var arrayParameterIndex = isExtension ? 1 : 0;
        var operandShift = isExtension ? 0 : 1;
        if (isExtension
            ? !method.IsStatic || parameters.Length is < 3 or > 8
                || parameters[0].ParameterType != typeof(PostgresFunctions)
                || callOperands.Length != parameters.Length
            : method.IsStatic || parameters.Length is < 2 or > 7
                || callOperands.Length != parameters.Length + 1)
            return false;
        var arrayOperand = operations[callOperands[1]];
        var arrayType = arrayOperand.ResultType;
        if (arrayType == typeof(byte[]) || RangeTypeFacts.IsRangeArray(arrayType)
            || (arrayType.GetElementType() is { IsArray: true } element && element != typeof(byte[])))
            throw new NotSupportedException("array_element requires a PostgreSQL array, not bytea, multirange, or a jagged array.");
        if (!parameters[arrayParameterIndex].ParameterType.IsArray)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedArrayParameter(visitor, analysis, operations, callOperands[1], out var array))
            return false;
        var indices = new string[parameters.Length - arrayParameterIndex - 1];
        for (var i = arrayParameterIndex + 1; i < parameters.Length; i++)
        {
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[i + operandShift], out var index))
                return false;
            indices[i - arrayParameterIndex - 1] = index;
        }
        var builder = new System.Text.StringBuilder();
        var wrap = arrayOperand.Operand is not { Kind: IrOperandKind.Column }
            && !(arrayOperand.Symbol is MethodInfo { DeclaringType: var wrapMarkerOwner, Name: nameof(SqlFunctions.Column) }
                && wrapMarkerOwner == typeof(SqlFunctions));
        if (wrap)
            builder.Append('(');
        builder.Append(array);
        if (wrap)
            builder.Append(')');
        foreach (var index in indices)
            builder.Append('[').Append(index).Append(']');
        sql = builder.ToString();
        return true;
    }

    private static bool TryRenderDecodedPostgresAnyAll(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, out bool needAlias, bool validateOnly = false)
    {
        sql = "";
        needAlias = false;
        var parameters = method.GetParameters();
        var keyword = method.Name == nameof(PostgresFunctions.any) ? "any" : "all";
        if (parameters.Length == 2)
        {
            if (callOperands.Length != 3 || !IsDecodedArrayOperand(operations, callOperands[2]))
                return false;
            ArraySqlTranslator.RequireArraySupport(visitor);
            if (validateOnly)
                return true;
            if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[1], out var column)
                || !TryRenderDecodedPostgresAnyAllArray(visitor, analysis, operations, callOperands[2], out var array))
                return false;
            sql = $"({column} = {keyword}({array}))";
            return true;
        }
        if (parameters.Length == 1)
        {
            if (callOperands.Length != 2 || !IsDecodedArrayOperand(operations, callOperands[1]))
                return false;
            ArraySqlTranslator.RequireArraySupport(visitor);
            if (validateOnly)
                return true;
            if (!TryRenderDecodedPostgresAnyAllArray(visitor, analysis, operations, callOperands[1], out var array))
                return false;
            needAlias = true;
            sql = $"{keyword}({array})";
            return true;
        }
        return false;
    }

    private static bool IsDecodedArrayOperand(IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        return operation.ResultType.IsArray;
    }

    private static bool TryRenderDecodedPostgresAnyAllArray(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var arrayOperation = operations[operandIndex];
        if (TryRenderDecodedPositionalParameter(visitor, arrayOperation.Operand, out sql))
            return true;
        if (arrayOperation.NodeType == ExpressionType.NewArrayInit
            && arrayOperation.ArrayElements is { } elements
            && arrayOperation.ResultType.IsArray && arrayOperation.ResultType.GetArrayRank() == 1
            && arrayOperation.ResultType.GetElementType() is { } elementType)
        {
            var folded = System.Array.CreateInstance(elementType, elements.Length);
            for (var i = 0; i < elements.Length; i++)
            {
                if (!TryReadDecodedConstantLiteral(operations, elements[i], out var literal))
                    return false;
                if (literal is null)
                {
                    if (elementType.IsValueType && Nullable.GetUnderlyingType(elementType) is null)
                        return false;
                    continue;
                }
                try
                {
                    var targetType = Nullable.GetUnderlyingType(elementType) ?? elementType;
                    folded.SetValue(Convert.ChangeType(literal, targetType, CultureInfo.InvariantCulture), i);
                }
                catch (Exception)
                {
                    return false;
                }
            }
            using var arrayVisitor = visitor.Clone();
            var parameterName = arrayVisitor.ParameterProvider.GetParamName();
            var foldedParameter = new Parameter(parameterName, folded)
            {
                Source = ParameterSource.TryCreate(Expression.Constant(folded, arrayOperation.ResultType))
            };
            arrayVisitor.Params.Add(foldedParameter);
            arrayVisitor.EmitParameter(foldedParameter);
            sql = arrayVisitor.ToString();
            return true;
        }
        if (arrayOperation.Operand is not { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            || (uint)slot >= (uint)analysis.Captures.Length
            || (uint)slot >= (uint)(analysis.Result?.Slots.Length ?? analysis.SlotSources.Length))
            return false;
        var slotSource = analysis.Result is { } result && (uint)slot < (uint)result.Slots.Length
            ? result.TryCreateSlotSource(slot)
            : ParameterSource.TryCreate(analysis.SlotSources[slot]);
        var values = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
        var capturedValue = values.ReadSlot(analysis, slot, visitor.QueryProvider);
        if (capturedValue is not System.Collections.IEnumerable)
            return false;
        using var capturedVisitor = visitor.Clone();
        var name = capturedVisitor.ParameterProvider.GetParamName();
        var parameter = new Parameter(name, capturedValue) { Source = slotSource };
        capturedVisitor.Params.Add(parameter);
        capturedVisitor.EmitParameter(parameter);
        sql = capturedVisitor.ToString();
        return true;
    }

    private static bool TryRenderDecodedPostgresArrayFunction(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        ArraySqlTranslator.RequireArraySupport(visitor);
        var parameters = method.GetParameters();
        if (parameters.Length is < 1 or > 3 || callOperands.Length != parameters.Length + 1)
            return false;
        for (var i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].ParameterType.IsArray && !IsDecodedArrayOperand(operations, callOperands[i + 1]))
                return false;
        }
        if (validateOnly)
            return true;
        var rendered = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].ParameterType.IsArray)
            {
                if (!TryRenderDecodedArrayParameter(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                    return false;
            }
            else
            {
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                    return false;
            }
        }
        sql = $"{method.Name}({string.Join(", ", rendered)})";
        return true;
    }

    private static bool TryRenderDecodedPostgresArrayToJson(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int arrayIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor);
        if (method.GetParameters().Length != 1)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedArrayParameter(visitor, analysis, operations, arrayIndex, out var array))
            return false;
        sql = $"{method.Name}({array})";
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonArrayKeyOperator(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, MethodInfo method, int documentIndex, int pathIndex, out string sql)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor);
        var operatorSql = method.Name switch
        {
            nameof(PostgresFunctions.json_exists_any) => "?|",
            nameof(PostgresFunctions.json_exists_all) => "?&",
            _ => null,
        };
        if (operatorSql is null || method.GetParameters().Length != 2
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, documentIndex, out var document)
            || !TryRenderDecodedArrayParameter(visitor, analysis, operations, pathIndex, out var path))
            return false;
        sql = $"({document} {operatorSql} {path})";
        return true;
    }

    private static bool TryRenderDecodedPostgresJsonArrayBuilder(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int arrayIndex, out string sql, bool validateOnly = false)
    {
        sql = "";
        JsonSqlTranslator.RequireJsonSupport(visitor);
        if (method.GetParameters().Length != 1)
            return false;
        var array = operations[arrayIndex];
        if (array.NodeType != ExpressionType.NewArrayInit || array.ArrayElements is not { } elements)
            return false;
        if (validateOnly)
            return true;
        var parts = new string[elements.Length];
        for (var i = 0; i < elements.Length; i++)
        {
            var valueIndex = elements[i];
            var value = operations[valueIndex];
            if (value.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                && value.ResultType == typeof(object) && value.OperatorMethod is null
                && value.ChildIndex is int unboxed)
                valueIndex = unboxed;
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, valueIndex, out parts[i]))
                return false;
        }
        sql = method.Name == nameof(PostgresFunctions.jsonb_array)
            ? "json_array(" + string.Join(", ", parts) + visitor.Kw(" returning jsonb)")
            : $"{method.Name}({string.Join(", ", parts)})";
        return true;
    }

    private static bool TryRenderDecodedArrayArgumentParameter(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        if (TryRenderDecodedInlineByteArrayArgument(visitor, analysis, operations, operandIndex, out sql))
            return true;

        sql = "";
        var scalar = operations[operandIndex];
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            scalar = operations[child];
        if (scalar.Operand is not { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            || (uint)slot >= (uint)analysis.Captures.Length
            || (uint)slot >= (uint)analysis.SlotSources.Length
            || analysis.Captures[slot].ValueType != typeof(byte[]))
            return false;

        var source = ParameterSource.FromCapture(analysis.Captures[slot]);
        if (!ReferenceEquals(visitor.QueryProvider, analysis.CommandRef)
            || !InvocationSlotBinder.TryResolveSourceHandles(source, analysis.Captures, analysis.Handles, out var handles)
            || !source.TryEvaluate(analysis.CommandRef, handles, out var evaluated)
            || evaluated is not (null or byte[]))
            return false;

        using var arrayVisitor = visitor.Clone();
        var parameterName = arrayVisitor.ParameterProvider.GetParamName();
        var parameter = new Parameter(parameterName, evaluated) { Source = source };
        arrayVisitor.Params.Add(parameter);
        arrayVisitor.EmitParameter(parameter);
        sql = arrayVisitor.ToString();
        return true;
    }

    private static bool TryRenderDecodedInlineByteArrayArgument(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var scalar = operations[operandIndex];
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            scalar = operations[child];
        if (scalar.ResultType != typeof(byte[])
            || scalar.NodeType is not (ExpressionType.NewArrayInit or ExpressionType.NewArrayBounds))
            return false;

        ParameterSource source;
        if (scalar.NodeType == ExpressionType.NewArrayInit)
        {
            if (scalar.ArrayElements is not { } elements)
                return false;
            var captures = new ShapeCapture?[elements.Length];
            var literals = new byte[elements.Length];
            for (var i = 0; i < elements.Length; i++)
            {
                var element = operations[elements[i]];
                while (element.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                    && element.OperatorMethod is null
                    && element.ChildIndex is int child
                    && (uint)child < (uint)operations.Length)
                    element = operations[child];
                if (element.Operand is { Kind: IrOperandKind.Literal, LiteralValue: byte literal })
                    literals[i] = literal;
                else if (element.Operand is { Kind: IrOperandKind.Literal, LiteralValue: int intLiteral })
                    literals[i] = unchecked((byte)intLiteral);
                else if (element.Operand is { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
                    && (uint)slot < (uint)analysis.Captures.Length
                    && (uint)slot < (uint)analysis.SlotSources.Length
                    && analysis.Captures[slot].ValueType == typeof(byte))
                    captures[i] = analysis.Captures[slot];
                else
                    return false;
            }
            source = ParameterSource.FromByteArrayElements(captures, literals);
        }
        else
        {
            if (scalar.ArrayElements is not [var lengthIndex])
                return false;
            var length = operations[lengthIndex];
            while (length.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                && length.OperatorMethod is null
                && length.ChildIndex is int child
                && (uint)child < (uint)operations.Length)
                length = operations[child];
            if (length.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: int lengthValue } || lengthValue < 0)
                return false;
            source = ParameterSource.FromByteArrayElements(new ShapeCapture?[lengthValue], new byte[lengthValue]);
        }

        if (!ReferenceEquals(visitor.QueryProvider, analysis.CommandRef)
            || !InvocationSlotBinder.TryResolveSourceHandles(source, analysis.Captures, analysis.Handles, out var handles)
            || !source.TryEvaluate(analysis.CommandRef, handles, out var evaluated)
            || evaluated is not byte[] value)
            return false;

        using var arrayVisitor = visitor.Clone();
        var parameterName = arrayVisitor.ParameterProvider.GetParamName();
        var parameter = new Parameter(parameterName, value) { Source = source };
        arrayVisitor.Params.Add(parameter);
        arrayVisitor.EmitParameter(parameter);
        sql = arrayVisitor.ToString();
        return true;
    }

    private static bool TryReadDecodedFraction(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out double value)
    {
        value = 0;
        var scalar = operations[operandIndex];
        var scalarIndex = operandIndex;
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            scalarIndex = child;
            scalar = operations[child];
        }
        if (scalar.Operand is { Kind: IrOperandKind.Literal, LiteralValue: not null } literal)
        {
            try
            {
                value = Convert.ToDouble(literal.LiteralValue, CultureInfo.InvariantCulture);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
        if (scalar.Operand is { Kind: IrOperandKind.PositionalParameter })
            return true;
        if (scalar.Operand is not { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            || (uint)slot >= (uint)analysis.Captures.Length
            || (uint)slot >= (uint)analysis.SlotSources.Length)
            return false;
        try
        {
            var values = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
            var captured = values.ReadSlot(analysis, slot, visitor.QueryProvider);
            if (captured is null)
                return false;
            value = Convert.ToDouble(captured, CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryRenderDecodedCatalogueParameter(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var scalar = operations[operandIndex];
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            scalar = operations[child];
        if (scalar.Operand is { Kind: IrOperandKind.Literal } literal
            && literal.LiteralValue is double or float)
        {
            var text = literal.LiteralValue is double value
                ? value.ToString("R", CultureInfo.InvariantCulture)
                : ((float)literal.LiteralValue).ToString("R", CultureInfo.InvariantCulture);
            sql = text.Contains('.') || text.Contains('E') || text.Contains('e') ? text : text + ".0";
            return true;
        }
        return TryRenderDecodedAggregateOperand(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryRenderDecodedAggregateOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        operandIndex = UnwrapDecodedNullableValue(operations, operandIndex);
        var scalar = operations[operandIndex];
        var scalarIndex = operandIndex;
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            scalarIndex = child;
            scalar = operations[child];
        }
        if (TryRenderDecodedPositionalParameter(visitor, scalar.Operand, out sql))
            return true;
        if (scalar.Operand is { Kind: IrOperandKind.LambdaParameter, LambdaParameterName: { } lambdaParameterName })
        {
            sql = lambdaParameterName;
            return true;
        }
        if (scalar.Operand is { Kind: IrOperandKind.Column })
            return TryRenderDecodedString(visitor, operations, scalar, false, out sql, scalar.ResultType);
        if (scalar.Operand is { Kind: IrOperandKind.CaptureSlot })
            return TryRenderDecodedScalarCaptureParameter(visitor, analysis, operations, scalarIndex, out sql);
        if (TryRenderDecodedInfixOperand(visitor, analysis, operations, scalar, out sql))
            return true;
        return TryRenderDecodedScalarOperand(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryRenderDecodedInfixOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation operation, out string sql)
    {
        sql = "";
        if (operation.OperatorMethod is not null || operation.HasConversion
            || operation.ChildIndex is not int leftIndex || operation.RightChildIndex is not int rightIndex)
            return false;
        var infix = operation.NodeType switch
        {
            ExpressionType.Equal => " = ",
            ExpressionType.NotEqual => " != ",
            ExpressionType.LessThan => " < ",
            ExpressionType.LessThanOrEqual => " <= ",
            ExpressionType.GreaterThan => " > ",
            ExpressionType.GreaterThanOrEqual => " >= ",
            ExpressionType.AndAlso => visitor.Kw(" and "),
            ExpressionType.OrElse => visitor.Kw(" or "),
            _ => null
        };
        if (infix is null)
            return false;
        if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, leftIndex, out var left)
            || !TryRenderDecodedAggregateOperand(visitor, analysis, operations, rightIndex, out var right))
            return false;
        sql = $"({left}{infix}{right})";
        return true;
    }

    private static bool TryValidateDecodedFilterPredicate(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        if (operation.NodeType == ExpressionType.Quote && operation.ChildIndex is int quoted)
            operation = operations[quoted];
        if (operation.NodeType != ExpressionType.Lambda || operation.ParameterTypes is not { Length: 0 }
            || operation.ChildIndex is not int body)
            return false;
        return IsRenderableDecodedPredicateOperand(visitor, analysis, operations, body);
    }

    private static bool IsRenderableDecodedPredicateOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex)
    {
        var scalar = operations[operandIndex];
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            operandIndex = child;
            scalar = operations[child];
        }
        if (scalar.OperatorMethod is not null || scalar.HasConversion)
            return false;
        if (scalar.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse
            && scalar.ChildIndex is int logicalLeft && scalar.RightChildIndex is int logicalRight)
            return IsRenderableDecodedPredicateOperand(visitor, analysis, operations, logicalLeft)
                && IsRenderableDecodedPredicateOperand(visitor, analysis, operations, logicalRight);
        if (scalar.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
                or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
            && scalar.ChildIndex is int leftIndex && scalar.RightChildIndex is int rightIndex)
            return IsRenderableDecodedPredicateValueOperand(visitor, analysis, operations, leftIndex)
                && IsRenderableDecodedPredicateValueOperand(visitor, analysis, operations, rightIndex);
        if (scalar.Operand is { Kind: IrOperandKind.Column, Member: PropertyInfo boolProperty }
            && TypeFacts.IsBoolean(scalar.ResultType)
            && MemberTranslator.ResolveConverter(visitor, boolProperty) is null)
            return true;
        return false;
    }

    private static bool IsRenderableDecodedPredicateValueOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex)
    {
        var scalar = operations[operandIndex];
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            operandIndex = child;
            scalar = operations[child];
        }
        if (scalar.Operand is { Kind: IrOperandKind.Column, ValueType: { } type, Member: PropertyInfo property })
            return (type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime)
                    || (type.IsPrimitive && type != typeof(bool) && type != typeof(char)))
                && MemberTranslator.ResolveConverter(visitor, property) is null;
        if (scalar.Operand is { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot })
            return slot >= 0 && slot < analysis.Captures.Length && slot < analysis.SlotSources.Length;
        if (scalar.Operand is { Kind: IrOperandKind.PositionalParameter, PositionalIndex: >= 0 })
            return true;
        if (scalar.Operand is { Kind: IrOperandKind.Literal, ValueType: { } literalType })
            return literalType != typeof(TimeSpan);
        return false;
    }

    private static bool TryRenderDecodedFilterPredicate(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        if (!TryValidateDecodedFilterPredicate(visitor, analysis, operations, operandIndex))
        {
            sql = "";
            return false;
        }
        var previousForceAlias = visitor.ForceAlias;
        visitor.ForceAlias = true;
        try
        {
            return TryRenderDecodedFilterPredicateCore(visitor, analysis, operations, operandIndex, out sql);
        }
        finally
        {
            visitor.ForceAlias = previousForceAlias;
        }
    }

    private static bool TryRenderDecodedFilterPredicateCore(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var operation = operations[operandIndex];
        if (operation.NodeType == ExpressionType.Quote && operation.ChildIndex is int quoted)
            operation = operations[quoted];
        if (operation.NodeType != ExpressionType.Lambda || operation.ParameterTypes is not { Length: 0 }
            || operation.ChildIndex is not int body)
            return false;
        return TryRenderDecodedPredicateOperand(visitor, analysis, operations, body, out sql);
    }

    private static bool TryRenderDecodedDateBuiltinOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
        => TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);

    private static bool TryRenderDecodedDatePartBuiltin(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (callOperands.Length != 3)
            return false;
        if (!TryReadDecodedConstantString(operations, callOperands[1], out var part))
            throw new NotSupportedException("The date part must be a constant string.");
        part = part.ToLowerInvariant();
        var numeric = method.Name == nameof(CommonFunctions.date_part);
        if (numeric && part != "epoch")
            throw new NotSupportedException(
                $"date_part only provides the numeric 'epoch' part; use extract for the '{part}' part.");
        if (!numeric && part == "epoch")
            throw new NotSupportedException("'epoch' is a numeric date part; use date_part.");
        if (!visitor.Dialect.SupportsDatePart(part))
            throw new NotSupportedException($"'{part}' is not a supported date part for this provider.");
        if (validateOnly)
            return true;
        if (!TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[2], out var value))
            return false;
        sql = visitor.Dialect.MakeDatePart(part, value);
        return true;
    }

    private static bool TryRenderDecodedFullTextBuiltin(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (callOperands.Length != 3)
            return false;
        if (validateOnly)
            return true;
        if (!TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[1], out var column)
            || !TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[2], out var search))
            return false;
        sql = visitor.Dialect.MakeBooleanPredicate(
            visitor.Dialect.MakeFullText(method.Name, column, search),
            visitor.IsPredicateContext);
        return true;
    }

    private static string QuoteDecodedSequenceName(BaseExpressionVisitor visitor, string name, string raw)
    {
        if (raw.Length == 0)
            throw new NotSupportedException($"The {name} sequence name must not be empty.");
        if (raw.IndexOf('\0') >= 0)
            throw new NotSupportedException($"The {name} sequence name must not contain a NUL character.");
        var parts = raw.Split('.');
        var quoted = new string[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length == 0)
                throw new NotSupportedException($"The {name} sequence name must not contain an empty component.");
            if (part.Length > 128)
                throw new NotSupportedException($"The {name} sequence name component must not exceed 128 characters.");
            quoted[i] = visitor.Dialect.QuoteIdentifier(part);
        }
        if (parts.Length > 2)
            throw new NotSupportedException($"The {name} sequence name must have at most two components (schema.name).");
        return string.Join('.', quoted);
    }

    private static bool TryRenderDecodedAggregateNumericArgument(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        if (operations[operandIndex].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && TryRenderDecodedNumericConversion(visitor, analysis, operations, operandIndex, out sql))
            return true;
        return TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryRenderDecodedNumericConversion(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var operation = operations[operandIndex];
        if (operation.NodeType is not (ExpressionType.Convert or ExpressionType.ConvertChecked)
            || operation.HasConversion || !IsAdmittedNumericConversionMethod(operation.OperatorMethod)
            || operation.ChildIndex is not int childIndex
            || (uint)childIndex >= (uint)operations.Length)
            return false;
        var sourceType = operations[childIndex].ResultType;
        var targetType = operation.ResultType;
        var cast = TypeFacts.TryGetNumericConversion(sourceType, targetType, out var underlying);
        if (!cast)
        {
            var sameUnderlying = (Nullable.GetUnderlyingType(sourceType) ?? sourceType)
                == (Nullable.GetUnderlyingType(targetType) ?? targetType);
            var boxing = targetType == typeof(object);
            if (!sameUnderlying && !boxing)
                return false;
        }
        string inner;
        if (operations[childIndex].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
        {
            if (!TryRenderDecodedNumericConversion(visitor, analysis, operations, childIndex, out inner))
                return false;
        }
        else if (!TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, childIndex, out inner))
            return false;
        sql = cast
            ? $"{visitor.Kw("cast(")}{inner}{visitor.Kw(" as ")}{visitor.Dialect.MakeTypeName(underlying)})"
            : inner;
        return true;
    }

    private static void ValidateDecodedFuzzyMaximum(string name, IrOperation[] operations, int operandIndex)
    {
        var operand = operations[operandIndex];
        while (operand.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operand.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operand = operations[child];
        var type = Nullable.GetUnderlyingType(operand.ResultType) ?? operand.ResultType;
        if (type == typeof(int) || type == typeof(short) || type == typeof(byte)
            || type == typeof(sbyte) || type == typeof(ushort))
            return;
        if (operand.Operand is { Kind: IrOperandKind.Literal, LiteralValue: { } value }
            && TryDecodeDecodedIntegerValue(value, out var decoded)
            && decoded is >= int.MinValue and <= int.MaxValue)
            return;
        throw new NotSupportedException(
            $"The {name} maximum_distance argument must fit a 32-bit integer; the '{type.Name}' operand would be truncated.");
    }

    private static bool TryDecodeDecodedIntegerValue(object? value, out long result)
    {
        switch (value)
        {
            case int i: result = i; return true;
            case byte b: result = b; return true;
            case sbyte sb: result = sb; return true;
            case short s: result = s; return true;
            case ushort us: result = us; return true;
            case uint ui: result = ui; return true;
            case long l: result = l; return true;
            case ulong ul when ul <= long.MaxValue: result = (long)ul; return true;
            default: result = 0; return false;
        }
    }

    private static bool TryReadDecodedConstantInteger(IrOperation[] operations, int operandIndex, out long value)
    {
        value = 0;
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal } literal)
            return false;
        switch (literal.LiteralValue)
        {
            case int i: value = i; return true;
            case byte b: value = b; return true;
            case sbyte sb: value = sb; return true;
            case short s: value = s; return true;
            case ushort us: value = us; return true;
            case uint ui: value = ui; return true;
            case long l: value = l; return true;
            case ulong ul when ul <= long.MaxValue: value = (long)ul; return true;
            default: return false;
        }
    }

    private static bool TryReadDecodedConstantString(IrOperation[] operations, int operandIndex, out string value)
    {
        value = "";
        var operation = operations[operandIndex];
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal } literal)
            return false;
        switch (literal.LiteralValue)
        {
            case string text:
                value = text;
                return true;
            case char character:
                value = character.ToString();
                return true;
            default:
                return false;
        }
    }

    private static bool TryRenderDecodedDateBuiltin(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (method.Name == nameof(CommonFunctions.date_trunc))
        {
            if (callOperands.Length != 3)
                return false;
            if (!TryReadDecodedConstantString(operations, callOperands[1], out var field))
                throw new NotSupportedException("The date_trunc field must be a constant string.");
            field = field.ToLowerInvariant();
            if (!visitor.Dialect.SupportsDateTruncField(field))
                throw new NotSupportedException($"'{field}' is not a supported date_trunc field for this provider.");
            if (validateOnly)
                return true;
            if (!TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[2], out var value))
                return false;
            sql = visitor.Dialect.MakeDateTrunc(field, value);
            return true;
        }
        if (method.Name == nameof(CommonFunctions.date_add))
        {
            if (callOperands.Length != 4)
                return false;
            if (!TryReadDecodedConstantString(operations, callOperands[1], out var field))
                throw new NotSupportedException("The date_add field must be a constant string.");
            field = field.ToLowerInvariant();
            if (!visitor.Dialect.SupportsDateAddField(field))
                throw new NotSupportedException($"'{field}' is not a supported date_add field for this provider.");
            if (validateOnly)
                return true;
            if (!TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[2], out var amount)
                || !TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[3], out var value))
                return false;
            sql = visitor.Dialect.MakeDateAdd(field, amount, visitor.Dialect.PromoteDateOperand(field, value));
            return true;
        }
        if (method.Name is nameof(CommonFunctions.date_diff) or nameof(CommonFunctions.date_diff_big))
        {
            if (callOperands.Length != 4)
                return false;
            if (!TryReadDecodedConstantString(operations, callOperands[1], out var field))
                throw new NotSupportedException("The date_diff field must be a constant string.");
            field = field.ToLowerInvariant();
            if (!visitor.Dialect.SupportsDateDiffField(field))
                throw new NotSupportedException($"'{field}' is not a supported date_diff field for this provider.");
            if (validateOnly)
                return true;
            if (!TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[2], out var start)
                || !TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[3], out var end))
                return false;
            sql = method.Name == nameof(CommonFunctions.date_diff_big)
                ? visitor.Dialect.MakeDateDiffBig(field, start, end)
                : visitor.Dialect.MakeDateDiff(field, start, end);
            return true;
        }
        if (method.Name == nameof(CommonFunctions.end_of_month))
        {
            if (callOperands.Length != 2)
                return false;
            if (validateOnly)
                return true;
            if (!TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[1], out var value))
                return false;
            sql = visitor.Dialect.MakeEndOfMonth(value);
            return true;
        }
        if (method.Name == nameof(CommonFunctions.date_from_parts))
        {
            if (callOperands.Length != 4)
                return false;
            if (validateOnly)
                return true;
            if (!TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[1], out var year)
                || !TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[2], out var month)
                || !TryRenderDecodedDateBuiltinOperand(visitor, analysis, operations, callOperands[3], out var day))
                return false;
            sql = visitor.Dialect.MakeDateFromParts(year, month, day);
            return true;
        }
        return false;
    }

    private static bool TryRenderDecodedPortableBinary(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        var parameters = method.GetParameters();
        if (parameters.Length != 1 || callOperands.Length != 2
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[1], out var operand))
            return false;
        sql = method.Name switch
        {
            nameof(CommonFunctions.base64_encode) => visitor.Dialect.MakeBase64Encode(operand),
            nameof(CommonFunctions.base64_decode) => visitor.Dialect.MakeBase64Decode(operand),
            _ => visitor.Dialect.MakeCryptGenRandom(operand),
        };
        return true;
    }

    private static void ValidateDecodedCryptGenRandom(IrOperation[] operations, int operandIndex)
    {
        if (TryReadDecodedConstantLiteral(operations, operandIndex, out var constant))
            PortableBinaryFunctionTranslator.ValidateCryptLengthValue(constant);
    }

    private static bool TryRenderDecodedConditionalBuiltinOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
        => TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);

    private static bool TryRenderDecodedConditionalBuiltin(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (method.Name == nameof(CommonFunctions.nullif))
        {
            if (callOperands.Length != 3)
                return false;
            if (validateOnly)
                return true;
            if (!TryRenderDecodedConditionalBuiltinOperand(visitor, analysis, operations, callOperands[1], out var value)
                || !TryRenderDecodedConditionalBuiltinOperand(visitor, analysis, operations, callOperands[2], out var other))
                return false;
            sql = visitor.Dialect.MakeNullIf(value, other);
            return true;
        }
        if (method.Name == nameof(CommonFunctions.iif))
        {
            if (visitor.Dialect.Iif is not { } iif || callOperands.Length != 4)
                return false;
            if (validateOnly)
                return true;
            if (!TryRenderDecodedConditionalBuiltinOperand(visitor, analysis, operations, callOperands[1], out var condition)
                || !TryRenderDecodedConditionalBuiltinOperand(visitor, analysis, operations, callOperands[2], out var whenTrue)
                || !TryRenderDecodedConditionalBuiltinOperand(visitor, analysis, operations, callOperands[3], out var whenFalse))
                return false;
            sql = iif.Render(condition, whenTrue, whenFalse);
            return true;
        }
        if (method.Name is nameof(CommonFunctions.greatest) or nameof(CommonFunctions.least))
        {
            if (callOperands.Length != 2)
                return false;
            var valuesOperation = operations[callOperands[1]];
            if (valuesOperation.NodeType == ExpressionType.NewArrayInit
                && valuesOperation.ArrayElements is { Length: 0 })
                throw new NotSupportedException("greatest/least requires at least one argument.");
            if (validateOnly)
                return true;
            string[] rendered;
            if (valuesOperation.NodeType == ExpressionType.NewArrayInit
                && valuesOperation.ArrayElements is { } elements)
            {
                rendered = new string[elements.Length];
                for (var i = 0; i < elements.Length; i++)
                    if (!TryRenderDecodedConditionalBuiltinOperand(visitor, analysis, operations, elements[i], out rendered[i]))
                        return false;
            }
            else if (!TryRenderDecodedConditionalBuiltinOperand(visitor, analysis, operations, callOperands[1], out var single))
                return false;
            else
                rendered = [single];
            sql = method.Name == nameof(CommonFunctions.greatest)
                ? visitor.Dialect.MakeGreatest(rendered)
                : visitor.Dialect.MakeLeast(rendered);
            return true;
        }
        return false;
    }

    private static bool TryRenderDecodedSqliteNativeScalar(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (visitor.Dialect.SqliteFunctions is not { } sqliteFunctions)
            return false;
        if (method.Name is nameof(SqliteFunctions.Match) or nameof(SqliteFunctions.FTS5bm25)
            or nameof(SqliteFunctions.Highlight) or nameof(SqliteFunctions.Snippet)
            or nameof(SqliteFunctions.Rank) or nameof(SqliteFunctions.RowId)
            or nameof(SqliteFunctions.FTS3Offsets) or nameof(SqliteFunctions.FTS3MatchInfo)
            or nameof(SqliteFunctions.FTS3Snippet))
            return TryRenderDecodedSqliteFtsScalar(visitor, analysis, operations, method, callOperands, out sql, validateOnly);
        if (method.Name is nameof(SqliteFunctions.printf) or nameof(SqliteFunctions.format)
            or nameof(SqliteFunctions.@char)
            or nameof(SqliteFunctions.json_array) or nameof(SqliteFunctions.json_object)
            or nameof(SqliteFunctions.json_array_insert) or nameof(SqliteFunctions.json_insert)
            or nameof(SqliteFunctions.json_replace) or nameof(SqliteFunctions.json_set)
            or nameof(SqliteFunctions.json_remove))
        {
            var leading = method.Name == nameof(SqliteFunctions.@char)
                || method.Name == nameof(SqliteFunctions.json_array)
                || method.Name == nameof(SqliteFunctions.json_object)
                ? 0 : 1;
            if (callOperands.Length != leading + 2)
                return false;
            var variadic = operations[callOperands[leading + 1]];
            if (variadic.NodeType != ExpressionType.NewArrayInit || variadic.ArrayElements is not { } elements)
                return false;
            if (validateOnly)
                return true;
            var renderedValues = new List<string>();
            for (var i = 0; i < leading; i++)
            {
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[i + 1], out var fixedValue))
                    return false;
                renderedValues.Add(fixedValue);
            }
            for (var i = 0; i < elements.Length; i++)
            {
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, elements[i], out var elementValue))
                    return false;
                renderedValues.Add(elementValue);
            }
            sql = sqliteFunctions.Render(method.Name, renderedValues);
            return true;
        }
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1)
            return false;
        if (validateOnly)
            return true;
        var rendered = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                return false;
        sql = sqliteFunctions.Render(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedSqliteFtsScalar(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (visitor.Dialect.SqliteFunctions is not { } sqliteFunctions || callOperands.Length < 2)
            return false;
        var name = method.Name;
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1)
            return false;
        var isRankUdf = name == nameof(SqliteFunctions.Rank)
            && parameters.Length > 0
            && parameters[0].ParameterType == typeof(byte[]);
        var renderName = isRankUdf ? "fts3_rank" : name;
        var tableTokenFirst = !isRankUdf && (name is nameof(SqliteFunctions.FTS5bm25)
            or nameof(SqliteFunctions.Highlight) or nameof(SqliteFunctions.Snippet)
            or nameof(SqliteFunctions.RowId) or nameof(SqliteFunctions.FTS3Offsets)
            or nameof(SqliteFunctions.FTS3MatchInfo) or nameof(SqliteFunctions.FTS3Snippet)
            or nameof(SqliteFunctions.Rank));
        var rendered = new List<string>(parameters.Length + 2);
        var firstHandled = false;
        if (tableTokenFirst)
        {
            if (!TryReadDecodedFtsString(operations, callOperands[1], out var token) || token.Length == 0)
                throw new NotSupportedException(
                    $"The first argument of the SQLite function '{name}' must be a constant non-empty table/alias token; a computed value is not accepted.");
            if (!validateOnly)
                rendered.Add(visitor.Dialect.QuoteIdentifier(token));
            firstHandled = true;
        }
        else if (name == nameof(SqliteFunctions.Match))
        {
            if (TryReadDecodedFtsString(operations, callOperands[1], out var token) && token.Length > 0)
            {
                if (!validateOnly)
                    rendered.Add(visitor.Dialect.QuoteIdentifier(token));
            }
            else if (TryRenderDecodedFtsMappedColumn(visitor, analysis, operations, callOperands[1], out var column))
            {
                if (!validateOnly)
                    rendered.Add(column);
            }
            else
                throw new NotSupportedException(
                    $"The first argument of the SQLite function '{name}' must be a mapped column or a constant non-empty table/alias token; a computed value is not accepted.");
            firstHandled = true;
        }

        if (name == nameof(SqliteFunctions.FTS5bm25))
        {
            if (parameters.Length == 2)
            {
                if (callOperands.Length != 3)
                    return false;
                var weights = operations[callOperands[2]];
                if (weights.NodeType != ExpressionType.NewArrayInit || weights.ArrayElements is not { } elements)
                    return false;
                if (validateOnly)
                    return true;
                for (var i = 0; i < elements.Length; i++)
                {
                    if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, elements[i], out var weight))
                        return false;
                    rendered.Add(weight);
                }
            }
            else if (parameters.Length != 1)
                return false;
        }
        else
        {
            if (validateOnly)
                return true;
            for (var p = firstHandled ? 1 : 0; p < parameters.Length; p++)
            {
                var argumentIndex = callOperands[p + 1];
                if (p > 0 && TryReadDecodedFtsString(operations, argumentIndex, out var constant))
                {
                    rendered.Add(visitor.EmitStableStringParameter(constant)!);
                    continue;
                }
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, argumentIndex, out var argument))
                    return false;
                rendered.Add(argument);
            }
        }
        sql = sqliteFunctions.Render(renderName, rendered);
        return true;
    }

    private static bool TryReadDecodedFtsString(IrOperation[] operations, int operandIndex, out string value)
    {
        value = "";
        var operation = operations[operandIndex];
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string text })
            return false;
        value = text;
        return true;
    }

    private static bool TryRenderDecodedFtsMappedColumn(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            operandIndex = child;
            operation = operations[child];
        }
        if (operation.Operand is not { Kind: IrOperandKind.Column, SourceType: { } source }
            || source != visitor.EntityType)
            return false;
        return TryRenderDecodedAggregateOperand(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryRenderDecodedMySqlNativeScalar(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (visitor.Dialect.MySqlFunctions is not { } mySqlFunctions)
            return false;
        var name = method.Name;
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1)
            return false;
        if (validateOnly)
            return true;
        if (name is nameof(MySqlFunctions.json_array) or nameof(MySqlFunctions.json_object)
            or nameof(MySqlFunctions.json_merge) or nameof(MySqlFunctions.json_contains_path)
            or nameof(MySqlFunctions.json_search) or nameof(MySqlFunctions.member_of)
            or nameof(MySqlFunctions.json_arrow) or nameof(MySqlFunctions.json_arrow_text))
            return TryRenderDecodedMySqlJsonGrammarScalar(
                visitor, analysis, operations, method, callOperands, mySqlFunctions, out sql);
        if (name == nameof(MySqlFunctions.get_format))
        {
            if (callOperands.Length != 3
                || !TryReadDecodedMySqlFormatKind(operations, callOperands[1], out var kind)
                || !TryReadDecodedUnwrappedStringLiteral(operations, callOperands[2], out var format)
                || format is not ("USA" or "JIS" or "ISO" or "EUR" or "INTERNAL"))
                throw new NotSupportedException(
                    "MySQL GET_FORMAT() requires a compile-time IANA format kind and format literal.");
            var keyword = kind switch
            {
                MySqlFormatKind.Date => "DATE",
                MySqlFormatKind.Time => "TIME",
                _ => "DATETIME"
            };
            sql = mySqlFunctions.Render(name,
                [keyword, visitor.RenderStringLiteral(format, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.Keyword)]);
            return true;
        }
        if (name == nameof(MySqlFunctions.name_const))
        {
            if (callOperands.Length != 3)
                throw new NotSupportedException(
                    "MySQL NAME_CONST() requires argument 0 to be a compile-time string literal.");
            if (!TryReadDecodedMySqlNameConst(operations, callOperands[1], out var label, out var isNull))
                throw new NotSupportedException(
                    "MySQL NAME_CONST() requires argument 0 to be a compile-time string literal.");
            if (isNull)
                throw new NotSupportedException("MySQL NAME_CONST() requires a non-null name literal.");
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[2], out var value))
                return false;
            sql = mySqlFunctions.Render(name,
                [visitor.RenderStringLiteral(label, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.Keyword), value]);
            return true;
        }
        if (name == nameof(MySqlFunctions.column_default))
        {
            if (callOperands.Length != 2
                || operations[callOperands[1]].NodeType != ExpressionType.MemberAccess
                || operations[callOperands[1]].Operand is not { Kind: IrOperandKind.Column })
                throw new NotSupportedException(
                    "MySQL DEFAULT() requires a column reference; constants, parameters, casts, and computed expressions are not supported.");
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out var column))
                return false;
            sql = mySqlFunctions.Render(name, [column]);
            return true;
        }
        if (name == nameof(MySqlFunctions.grouping))
        {
            if (callOperands.Length != 2)
                return false;
            var arrayOperation = operations[callOperands[1]];
            if (arrayOperation.NodeType != ExpressionType.NewArrayInit || arrayOperation.ArrayElements is not { } elements)
                return false;
            var values = new string[elements.Length];
            for (var i = 0; i < elements.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, elements[i], out values[i]))
                    return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name is nameof(MySqlFunctions.next_value_for) or nameof(MySqlFunctions.nextval)
            or nameof(MySqlFunctions.setval) or nameof(MySqlFunctions.lastval)
            or nameof(MySqlFunctions.previous_value_for))
        {
            if (parameters.Length == 0 || callOperands.Length != parameters.Length + 1)
                return false;
            var sequenceArguments = new string[parameters.Length];
            if (TryReadDecodedMySqlCompileTimeString(operations, callOperands[1], allowNull: false,
                    out var sequence, out _))
                sequenceArguments[0] = visitor.RenderStringLiteral(
                    sequence!, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.Keyword);
            else if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out sequenceArguments[0]))
                return false;
            for (var i = 1; i < parameters.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[i + 1], out sequenceArguments[i]))
                    return false;
            sql = mySqlFunctions.Render(name, sequenceArguments);
            return true;
        }
        if (name == nameof(MySqlFunctions.sformat))
        {
            if (callOperands.Length != 3)
                return false;
            var arrayOperation = operations[callOperands[2]];
            if (arrayOperation.NodeType != ExpressionType.NewArrayInit || arrayOperation.ArrayElements is not { } elements)
                return false;
            var values = new string[elements.Length + 1];
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out values[0]))
                return false;
            for (var i = 0; i < elements.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, elements[i], out values[i + 1]))
                    return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name == nameof(MySqlFunctions.json_array_intersect))
        {
            if (callOperands.Length != 4)
                return false;
            var restOperation = operations[callOperands[3]];
            if (restOperation.NodeType != ExpressionType.NewArrayInit || restOperation.ArrayElements is not { } rest)
                return false;
            var values = new string[rest.Length + 2];
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out values[0])
                || !TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[2], out values[1]))
                return false;
            for (var i = 0; i < rest.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, rest[i], out values[i + 2]))
                    return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name == nameof(MySqlFunctions.json_object_filter_keys))
        {
            if (callOperands.Length != 3)
                return false;
            var keysOperation = operations[callOperands[2]];
            if (keysOperation.NodeType != ExpressionType.NewArrayInit || keysOperation.ArrayElements is not { } keys)
                return false;
            if (keys.Length == 0)
                throw new NotSupportedException(
                    "The json_object_filter_keys function requires at least one value argument.");
            var values = new string[keys.Length + 1];
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out values[0]))
                return false;
            for (var i = 0; i < keys.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, keys[i], out values[i + 1]))
                    return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name == nameof(MySqlFunctions.json_key_value))
        {
            if (callOperands.Length != 3)
                return false;
            var values = new string[2];
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out values[0]))
                return false;
            if (TryReadDecodedMySqlCompileTimeString(operations, callOperands[2], allowNull: true,
                    out var path, out var isNull))
                values[1] = isNull
                    ? "null"
                    : visitor.RenderStringLiteral(path!, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.Keyword);
            else if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[2], out values[1]))
                return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name == nameof(MySqlFunctions.column_create))
        {
            if (callOperands.Length != 2)
                return false;
            var arrayOperation = operations[callOperands[1]];
            if (arrayOperation.NodeType != ExpressionType.NewArrayInit || arrayOperation.ArrayElements is not { } elements)
                return false;
            if (elements.Length < 2)
                throw new NotSupportedException(
                    "The column_create function requires at least one value argument.");
            var values = new string[elements.Length];
            for (var i = 0; i < elements.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, elements[i], out values[i]))
                    return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name is nameof(MySqlFunctions.column_add) or nameof(MySqlFunctions.column_delete))
        {
            if (callOperands.Length != 3)
                return false;
            var restOperation = operations[callOperands[2]];
            if (restOperation.NodeType != ExpressionType.NewArrayInit || restOperation.ArrayElements is not { } rest)
                return false;
            if ((name == nameof(MySqlFunctions.column_add) && rest.Length < 2)
                || (name == nameof(MySqlFunctions.column_delete) && rest.Length < 1))
                throw new NotSupportedException(
                    $"The {name} function requires at least one value argument.");
            var values = new string[rest.Length + 1];
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out values[0]))
                return false;
            for (var i = 0; i < rest.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, rest[i], out values[i + 1]))
                    return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name == nameof(MySqlFunctions.decode_oracle))
        {
            if (callOperands.Length != 5)
                return false;
            var restOperation = operations[callOperands[4]];
            if (restOperation.NodeType != ExpressionType.NewArrayInit || restOperation.ArrayElements is not { } rest)
                return false;
            var values = new string[rest.Length + 3];
            for (var i = 0; i < 3; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[i + 1], out values[i]))
                    return false;
            for (var i = 0; i < rest.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, rest[i], out values[i + 3]))
                    return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name is nameof(MySqlFunctions.field) or nameof(MySqlFunctions.elt)
            or nameof(MySqlFunctions.make_set))
        {
            if (callOperands.Length != 3)
                return false;
            var variadic = operations[callOperands[2]];
            if (variadic.NodeType != ExpressionType.NewArrayInit || variadic.ArrayElements is not { } elements)
                return false;
            if (elements.Length == 0)
                throw new NotSupportedException($"The {name} function requires at least one value argument.");
            var values = new string[elements.Length + 1];
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out values[0]))
                return false;
            for (var i = 0; i < elements.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, elements[i], out values[i + 1]))
                    return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name == nameof(MySqlFunctions.export_set)
            && callOperands.Length == 6
            && TryReadDecodedConstantInteger(operations, callOperands[5], out var bitCount)
            && bitCount is < 0 or > 64)
            throw new NotSupportedException(
                $"The export_set function requires a bit count between 0 and 64 (got {bitCount.ToString(CultureInfo.InvariantCulture)}).");
        if (name == nameof(MySqlFunctions.weight_string) && parameters.Length == 3)
        {
            if (!TryReadDecodedWeightStringCast(operations, callOperands[2], out var cast))
                throw new NotSupportedException(
                    "The weight_string function requires a constant cast (MySqlWeightStringCast.Char or MySqlWeightStringCast.Binary).");
            if (!TryReadDecodedWeightStringLength(operations, callOperands[3], out var length))
                throw new NotSupportedException("The weight_string function requires a constant length.");
            if (length < 1)
                throw new NotSupportedException("The weight_string function requires a length of at least 1.");
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out var value))
                return false;
            sql = mySqlFunctions.Render(name,
                [value, cast == MySqlWeightStringCast.Char ? "CHAR" : "BINARY", length.ToString(CultureInfo.InvariantCulture)]);
            return true;
        }
        var rendered = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                return false;
        sql = mySqlFunctions.Render(name, rendered);
        return true;
    }

    private static bool TryRenderDecodedMySqlScalarOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        if (operations[operandIndex].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
        {
            if (TryRenderDecodedNumericConversion(visitor, analysis, operations, operandIndex, out sql))
                return true;
            var conversion = operations[operandIndex];
            if (conversion.OperatorMethod is not null || conversion.HasConversion
                || conversion.ChildIndex is not int child
                || (uint)child >= (uint)operations.Length
                || operations[child].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: null }
                || !TryRenderDecodedAggregateOperand(visitor, analysis, operations, child, out sql))
                return false;
            return true;
        }
        return TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryRenderDecodedMySqlJsonGrammarScalar(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, IMySqlFunctions mySqlFunctions, out string sql)
    {
        sql = "";
        var name = method.Name;
        var parameters = method.GetParameters();
        if (name is nameof(MySqlFunctions.json_array) or nameof(MySqlFunctions.json_object))
        {
            if (callOperands.Length != 2)
                return false;
            var arrayOperation = operations[callOperands[1]];
            if (arrayOperation.NodeType != ExpressionType.NewArrayInit || arrayOperation.ArrayElements is not { } elements)
                return false;
            if (name == nameof(MySqlFunctions.json_object) && (elements.Length & 1) != 0)
                throw new NotSupportedException(
                    "MySQL JSON_OBJECT() requires an even number of key/value arguments.");
            var values = new string[elements.Length];
            for (var i = 0; i < elements.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, elements[i], out values[i]))
                    return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name == nameof(MySqlFunctions.json_merge))
        {
            if (callOperands.Length != 4)
                return false;
            var restOperation = operations[callOperands[3]];
            if (restOperation.NodeType != ExpressionType.NewArrayInit || restOperation.ArrayElements is not { } rest)
                return false;
            var values = new string[rest.Length + 2];
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out values[0])
                || !TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[2], out values[1]))
                return false;
            for (var i = 0; i < rest.Length; i++)
                if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, rest[i], out values[i + 2]))
                    return false;
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name == nameof(MySqlFunctions.json_contains_path))
        {
            if (callOperands.Length != 4)
                return false;
            var pathsOperation = operations[callOperands[3]];
            if (pathsOperation.NodeType != ExpressionType.NewArrayInit || pathsOperation.ArrayElements is not { } paths)
                return false;
            if (paths.Length == 0)
                throw new NotSupportedException("The json_contains_path function requires at least one path argument.");
            RequireDecodedMySqlOneOrAll(operations, callOperands[2], "JSON_CONTAINS_PATH");
            for (var i = 0; i < paths.Length; i++)
                if (!TryReadDecodedMySqlCompileTimeString(operations, paths[i], allowNull: true, out _, out _))
                    throw new NotSupportedException(
                        "MySQL JSON_CONTAINS_PATH() requires every path argument to be a compile-time string literal.");
            var values = new string[paths.Length + 2];
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out values[0]))
                return false;
            values[1] = RenderDecodedMySqlGrammarString(visitor, operations, callOperands[2], allowNull: false);
            for (var i = 0; i < paths.Length; i++)
                values[i + 2] = RenderDecodedMySqlGrammarString(visitor, operations, paths[i], allowNull: true);
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name == nameof(MySqlFunctions.json_search))
        {
            if (parameters.Length is not (3 or 4 or 5) || callOperands.Length != parameters.Length + 1)
                return false;
            var fixedCount = parameters.Length == 5 ? 4 : parameters.Length;
            var argumentIndices = new List<int>(fixedCount + 4);
            for (var i = 0; i < fixedCount; i++)
                argumentIndices.Add(callOperands[i + 1]);
            if (parameters.Length == 5)
            {
                var pathsOperation = operations[callOperands[5]];
                if (pathsOperation.NodeType != ExpressionType.NewArrayInit
                    || pathsOperation.ArrayElements is not { } paths)
                    return false;
                argumentIndices.AddRange(paths);
            }
            if (argumentIndices.Count < 3)
                throw new NotSupportedException("The json_search function requires at least one value argument.");
            RequireDecodedMySqlOneOrAll(operations, argumentIndices[1], "JSON_SEARCH");
            if (argumentIndices.Count > 3
                && (!TryReadDecodedMySqlCompileTimeString(operations, argumentIndices[3], allowNull: true,
                        out var escape, out var escapeIsNull)
                    || (!escapeIsNull && escape?.Length != 1)))
                throw new NotSupportedException(
                    "MySQL JSON_SEARCH() requires escape_char to be a compile-time single-character literal.");
            for (var i = 4; i < argumentIndices.Count; i++)
                if (!TryReadDecodedMySqlCompileTimeString(operations, argumentIndices[i], allowNull: true, out _, out _))
                    throw new NotSupportedException(
                        "MySQL JSON_SEARCH() requires every path argument to be a compile-time string literal.");
            var values = new string[argumentIndices.Count];
            for (var i = 0; i < argumentIndices.Count; i++)
            {
                if (i == 0 || i == 2)
                {
                    if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, argumentIndices[i], out values[i]))
                        return false;
                }
                else
                    values[i] = RenderDecodedMySqlGrammarString(visitor, operations, argumentIndices[i], allowNull: true);
            }
            sql = mySqlFunctions.Render(name, values);
            return true;
        }
        if (name == nameof(MySqlFunctions.member_of))
        {
            if (callOperands.Length != 3)
                return false;
            if (!TryReadDecodedMySqlCompileTimeString(operations, callOperands[2], allowNull: false, out _, out _))
                throw new NotSupportedException(
                    "MySQL MEMBER OF requires argument 1 to be a compile-time JSON-array string literal.");
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out var value))
                return false;
            var array = RenderDecodedMySqlGrammarString(visitor, operations, callOperands[2], allowNull: false);
            sql = mySqlFunctions.Render(name, [value, array]);
            return true;
        }
        if (name is nameof(MySqlFunctions.json_arrow) or nameof(MySqlFunctions.json_arrow_text))
        {
            var op = name == nameof(MySqlFunctions.json_arrow) ? "->" : "->>";
            if (callOperands.Length != 3)
                return false;
            if (!IsDecodedMySqlColumnReference(operations, callOperands[1]))
                throw new NotSupportedException(
                    $"MySQL operator '{op}' requires argument 0 to be a column reference.");
            if (!TryReadDecodedUnwrappedStringLiteral(operations, callOperands[2], out var path))
                throw new NotSupportedException(
                    $"MySQL operator '{op}' requires argument 1 to be a compile-time string literal.");
            if (!TryRenderDecodedMySqlScalarOperand(visitor, analysis, operations, callOperands[1], out var column))
                return false;
            var literal = visitor.RenderStringLiteral(
                path, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.Keyword);
            sql = mySqlFunctions.Render(name, [column, literal]);
            return true;
        }
        return false;
    }

    private static bool TryReadDecodedMySqlCompileTimeString(IrOperation[] operations, int operandIndex,
        bool allowNull, out string? text, out bool isNull)
    {
        text = null;
        isNull = false;
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal } literal)
            return false;
        if (literal.LiteralValue is null)
        {
            if (!allowNull)
                return false;
            isNull = true;
            return true;
        }
        if (literal.LiteralValue is string value)
        {
            text = value;
            return true;
        }
        return false;
    }

    private static string RequireDecodedMySqlOneOrAll(IrOperation[] operations, int operandIndex, string function)
    {
        if (!TryReadDecodedMySqlCompileTimeString(operations, operandIndex, allowNull: false,
                out var value, out _)
            || value is not ("one" or "all"))
            throw new NotSupportedException(
                $"MySQL {function}() requires one_or_all to be the compile-time literal 'one' or 'all'.");
        return value;
    }

    private static string RenderDecodedMySqlGrammarString(BaseExpressionVisitor visitor, IrOperation[] operations,
        int operandIndex, bool allowNull)
    {
        if (!TryReadDecodedMySqlCompileTimeString(operations, operandIndex, allowNull, out var text, out var isNull))
            throw new NotSupportedException(
                "MySQL JSON grammar argument must be a compile-time string literal.");
        return isNull
            ? "null"
            : visitor.RenderStringLiteral(text!, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.Keyword);
    }

    private static bool IsDecodedMySqlColumnReference(IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        return operation.NodeType == ExpressionType.MemberAccess
            && operation.Operand is { Kind: IrOperandKind.Column };
    }

    private static bool TryReadDecodedMySqlFormatKind(IrOperation[] operations, int operandIndex, out MySqlFormatKind kind)
    {
        kind = default;
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal } literal)
            return false;
        switch (literal.LiteralValue)
        {
            case MySqlFormatKind value when Enum.IsDefined(value):
                kind = value;
                return true;
            case int raw when Enum.IsDefined(typeof(MySqlFormatKind), raw):
                kind = (MySqlFormatKind)raw;
                return true;
            default:
                return false;
        }
    }

    private static bool TryReadDecodedUnwrappedStringLiteral(IrOperation[] operations, int operandIndex, out string value)
    {
        value = "";
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string text })
            return false;
        value = text;
        return true;
    }

    private static bool TryReadDecodedMySqlNameConst(IrOperation[] operations, int operandIndex,
        out string name, out bool isNull)
    {
        name = "";
        isNull = false;
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal } literal)
            return false;
        if (literal.LiteralValue is null)
        {
            isNull = true;
            return true;
        }
        if (literal.LiteralValue is string text)
        {
            name = text;
            return true;
        }
        return false;
    }

    private static bool TryReadDecodedWeightStringCast(IrOperation[] operations, int operandIndex, out MySqlWeightStringCast cast)
    {
        cast = default;
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal } literal)
            return false;
        switch (literal.LiteralValue)
        {
            case MySqlWeightStringCast value when Enum.IsDefined(value):
                cast = value;
                return true;
            case int raw when Enum.IsDefined(typeof(MySqlWeightStringCast), raw):
                cast = (MySqlWeightStringCast)raw;
                return true;
            default:
                return false;
        }
    }

    private static bool TryReadDecodedWeightStringLength(IrOperation[] operations, int operandIndex, out int length)
    {
        length = 0;
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: int value })
            return false;
        length = value;
        return true;
    }

    private static bool TryRenderDecodedSqlServerScalarOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
        => TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);

    private static bool TryRenderDecodedSqlServerScalar(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        if (callOperands.Length < 1 || visitor.Dialect.SqlServerFunctions is not { } functions)
            return false;
        if (method.Name == nameof(SqlServerFunctions.square))
        {
            if (callOperands.Length != 2)
                return false;
            var argument = operations[callOperands[1]];
            string renderedSquare;
            if (argument.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
            {
                if (!TryRenderDecodedNumericConversion(visitor, analysis, operations, callOperands[1], out renderedSquare))
                    return false;
            }
            else if (!TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, callOperands[1], out renderedSquare))
                return false;
            sql = functions.Render(method.Name, [renderedSquare]);
            return true;
        }
        if (method.Name == nameof(SqlServerFunctions.edit_distance) && callOperands.Length > 3)
            ValidateDecodedFuzzyMaximum(method.Name, operations, callOperands[3]);
        if (method.Name is nameof(SqlServerFunctions.left_shift) or nameof(SqlServerFunctions.right_shift)
            or nameof(SqlServerFunctions.bit_count) or nameof(SqlServerFunctions.get_bit)
            or nameof(SqlServerFunctions.set_bit))
        {
            if (callOperands.Length < 2)
                return false;
            var first = operations[callOperands[1]];
            if (first.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
                return false;
            var operandType = Nullable.GetUnderlyingType(method.GetParameters()[0].ParameterType)
                ?? method.GetParameters()[0].ParameterType;
            var bitType = operandType == typeof(byte) ? "tinyint"
                : operandType == typeof(short) ? "smallint"
                : operandType == typeof(int) ? "int"
                : operandType == typeof(long) ? "bigint"
                : throw new NotSupportedException(
                    $"The bit-manipulation operand type '{operandType.Name}' has no SQL Server equivalent.");
            if (!TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, callOperands[1], out var operand))
                return false;
            string? amount = null;
            if (callOperands.Length > 2
                && !TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, callOperands[2], out amount))
                return false;
            string? value = null;
            if (callOperands.Length > 3
                && !TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, callOperands[3], out value))
                return false;
            sql = functions.RenderBit(method.Name, operand, bitType, amount, value);
            return true;
        }
        if (method.Name is nameof(SqlServerFunctions.try_cast) or nameof(SqlServerFunctions.try_convert))
        {
            if (callOperands.Length is < 2 or > 3)
                return false;
            var targetType = method.IsGenericMethod ? method.GetGenericArguments()[0] : typeof(string);
            if (!TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, callOperands[1], out var value))
                return false;
            string? style = null;
            if (method.Name == nameof(SqlServerFunctions.try_convert) && callOperands.Length == 3)
            {
                if (!TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, callOperands[2], out var styleText))
                    return false;
                style = styleText == "null" ? "CAST(NULL AS int)" : styleText;
            }
            sql = method.Name == nameof(SqlServerFunctions.try_convert)
                ? visitor.Dialect.MakeTryConvert(value, targetType, style)
                : visitor.Dialect.MakeTryCast(value, targetType);
            return true;
        }
        if (method.Name is nameof(SqlServerFunctions.next_value_for) or nameof(SqlServerFunctions.nextval))
        {
            if (callOperands.Length != 2)
                throw new NotSupportedException($"The {method.Name} function requires exactly one sequence name.");
            if (!TryReadDecodedConstantString(operations, callOperands[1], out var rawSequence))
                throw new NotSupportedException($"The {method.Name} function requires a constant string sequence name.");
            var quoted = QuoteDecodedSequenceName(visitor, method.Name, rawSequence);
            sql = functions.Render(method.Name, [quoted]);
            return true;
        }
        long? precision = null;
        if (method.Name is nameof(SqlServerFunctions.timefromparts)
            or nameof(SqlServerFunctions.datetime2fromparts)
            or nameof(SqlServerFunctions.datetimeoffsetfromparts))
        {
            if (!TryReadDecodedConstantInteger(operations, callOperands[^1], out var precisionValue))
                throw new NotSupportedException(
                    $"The {method.Name} precision must be a constant integer between 0 and 7.");
            if (precisionValue is < 0 or > 7)
                throw new NotSupportedException($"The {method.Name} precision must be between 0 and 7.");
            precision = precisionValue;
        }
        string[] rendered;
        if (method.Name is nameof(SqlServerFunctions.json_array) or nameof(SqlServerFunctions.json_object))
        {
            if (callOperands.Length != 2)
                return false;
            var valuesOperation = operations[callOperands[1]];
            if (valuesOperation.NodeType == ExpressionType.NewArrayInit
                && valuesOperation.ArrayElements is { } elements)
            {
                rendered = new string[elements.Length];
                for (var i = 0; i < elements.Length; i++)
                    if (!TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, elements[i], out rendered[i]))
                        return false;
            }
            else if (valuesOperation.ResultType.IsArray)
                throw new NotSupportedException(
                    $"The {method.Name} function does not support a runtime array argument; pass the values directly.");
            else
                return false;
        }
        else if (method.Name is nameof(SqlServerFunctions.checksum)
            or nameof(SqlServerFunctions.binary_checksum))
        {
            if (callOperands.Length != 2)
                return false;
            var valuesOperation = operations[callOperands[1]];
            if (valuesOperation.NodeType == ExpressionType.NewArrayInit
                && valuesOperation.ArrayElements is { } elements)
            {
                if (elements.Length == 0)
                    throw new NotSupportedException($"The {method.Name} function requires at least one argument.");
                rendered = new string[elements.Length];
                for (var i = 0; i < elements.Length; i++)
                    if (!TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, elements[i], out rendered[i]))
                        return false;
            }
            else if (valuesOperation.ResultType.IsArray)
                throw new NotSupportedException(
                    $"The {method.Name} function does not support a runtime array argument; pass the values directly.");
            else
                return false;
        }
        else if (method.Name == nameof(SqlServerFunctions.formatmessage))
        {
            if (callOperands.Length != 3)
                return false;
            var valuesOperation = operations[callOperands[2]];
            if (valuesOperation.NodeType == ExpressionType.NewArrayInit
                && valuesOperation.ArrayElements is { } elements)
            {
                if (elements.Length > 20)
                    throw new NotSupportedException("The formatmessage function accepts at most 20 formatting arguments.");
                rendered = new string[elements.Length + 1];
                if (!TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, callOperands[1], out rendered[0]))
                    return false;
                for (var i = 0; i < elements.Length; i++)
                    if (!TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, elements[i], out rendered[i + 1]))
                        return false;
            }
            else if (valuesOperation.ResultType.IsArray)
                throw new NotSupportedException(
                    "The formatmessage function does not support a runtime array argument; pass the values directly.");
            else
                return false;
        }
        else
        {
            rendered = new string[callOperands.Length - 1];
            for (var i = 0; i < rendered.Length; i++)
            {
                var operandIndex = callOperands[i + 1];
                if (i == 0
                    && (method.Name is nameof(SqlServerFunctions.datename) or nameof(SqlServerFunctions.date_bucket))
                    && TryReadDecodedConstantString(operations, operandIndex, out var datePart))
                {
                    rendered[i] = visitor.RenderStringLiteral(datePart, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.Keyword);
                    continue;
                }
                if (!TryRenderDecodedSqlServerScalarOperand(visitor, analysis, operations, operandIndex, out rendered[i]))
                    return false;
            }
        }
        if (precision is { } normalizedPrecision)
            rendered[^1] = normalizedPrecision.ToString(CultureInfo.InvariantCulture);
        if (method.Name is nameof(SqlServerFunctions.regexp_substr) or nameof(SqlServerFunctions.regexp_instr))
        {
            var matchTypeIndex = method.Name == nameof(SqlServerFunctions.regexp_substr) ? 4 : 5;
            if (rendered.Length > matchTypeIndex)
                rendered[matchTypeIndex] = $"cast({rendered[matchTypeIndex]} as varchar(4000))";
        }
        var expression = functions.Render(method.Name, rendered);
        if (method.Name is nameof(SqlServerFunctions.json_contains) or nameof(SqlServerFunctions.json_path_exists))
            expression = visitor.Dialect.MakeBooleanPredicate($"{expression} = 1", visitor.IsPredicateContext);
        sql = expression;
        return true;
    }

    private static bool TryRenderDecodedChooseOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
        => TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);

    private static bool TryRenderDecodedChoose(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int[] callOperands, out string sql)
    {
        sql = "";
        if (callOperands.Length != 3
            || !TryRenderDecodedChooseOperand(visitor, analysis, operations, callOperands[1], out var index))
            return false;
        var rendered = new List<string> { index };
        var valuesOperation = operations[callOperands[2]];
        if (valuesOperation.NodeType == ExpressionType.NewArrayInit
            && valuesOperation.ArrayElements is { } elements)
        {
            for (var i = 0; i < elements.Length; i++)
            {
                if (!TryRenderDecodedChooseOperand(visitor, analysis, operations, elements[i], out var value))
                    return false;
                rendered.Add(value);
            }
        }
        else if (!TryRenderDecodedChooseOperand(visitor, analysis, operations, callOperands[2], out var single))
            return false;
        else
            rendered.Add(single);
        sql = $"choose({string.Join(", ", rendered)})";
        return true;
    }

    private static bool TryRenderDecodedMultiIfOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
        => TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);

    private static bool TryRenderDecodedMultiIf(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (visitor.Dialect.MultiIf is not { } multiIf || callOperands.Length != 2)
            return false;
        var branchesOperation = operations[callOperands[1]];
        if (branchesOperation.NodeType != ExpressionType.NewArrayInit
            || branchesOperation.ArrayElements is not { Length: > 0 } branchElements)
            throw new NotSupportedException("The multiIf branches must be inline when(...)/otherwise(...) calls.");
        var branches = new List<(int? Condition, int Value)>(branchElements.Length);
        var hasElse = false;
        for (var i = 0; i < branchElements.Length; i++)
        {
            var branch = operations[branchElements[i]];
            if (branch.Symbol is not MethodInfo branchMethod
                || branchMethod.DeclaringType != typeof(ClickHouseFunctions)
                || branchMethod.Name is not (nameof(ClickHouseFunctions.when) or nameof(ClickHouseFunctions.otherwise))
                || !branch.HasCallReceiver || branch.CallOperands is not { Length: > 0 } branchOperands)
                throw new NotSupportedException("The multiIf branches must be inline when(...)/otherwise(...) calls.");
            if (branchMethod.Name == nameof(ClickHouseFunctions.otherwise))
            {
                if (i != branchElements.Length - 1)
                    throw new NotSupportedException("The multiIf otherwise(...) branch must be the last one.");
                if (branchOperands.Length != 2)
                    throw new NotSupportedException("The multiIf branches must be inline when(...)/otherwise(...) calls.");
                hasElse = true;
                branches.Add((null, branchOperands[1]));
            }
            else
            {
                if (branchOperands.Length != 3)
                    throw new NotSupportedException("A multiIf when(...) branch requires a condition and a value.");
                branches.Add((branchOperands[1], branchOperands[2]));
            }
        }
        if (!hasElse)
            throw new NotSupportedException("multiIf requires a final otherwise(...) branch.");
        if (branches.Count < 2)
            throw new NotSupportedException("multiIf requires at least one when(...) branch.");
        if (validateOnly)
            return true;
        var rendered = new List<string>(branches.Count * 2);
        for (var i = 0; i < branches.Count; i++)
        {
            if (branches[i].Condition is int condition)
            {
                if (!TryRenderDecodedMultiIfOperand(visitor, analysis, operations, condition, out var conditionSql))
                    return false;
                rendered.Add(conditionSql);
            }
            if (!TryRenderDecodedMultiIfOperand(visitor, analysis, operations, branches[i].Value, out var valueSql))
                return false;
            rendered.Add(valueSql);
        }
        sql = multiIf.Render(rendered, Nullable.GetUnderlyingType(method.ReturnType) ?? method.ReturnType);
        return true;
    }

    private static bool TryRenderDecodedPredicateOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var scalar = operations[operandIndex];
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            operandIndex = child;
            scalar = operations[child];
        }
        if (scalar.OperatorMethod is not null || scalar.HasConversion)
            return false;
        if (scalar.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse
            && scalar.ChildIndex is int logicalLeft && scalar.RightChildIndex is int logicalRight)
        {
            if (!TryRenderDecodedPredicateOperand(visitor, analysis, operations, logicalLeft, out var leftPredicate)
                || !TryRenderDecodedPredicateOperand(visitor, analysis, operations, logicalRight, out var rightPredicate))
                return false;
            var keyword = scalar.NodeType == ExpressionType.AndAlso ? visitor.Kw(" and ") : visitor.Kw(" or ");
            sql = $"({leftPredicate}{keyword}{rightPredicate})";
            return true;
        }
        if (scalar.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
                or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
            && scalar.ChildIndex is int leftIndex && scalar.RightChildIndex is int rightIndex)
        {
            var infix = scalar.NodeType switch
            {
                ExpressionType.Equal => " = ",
                ExpressionType.NotEqual => " != ",
                ExpressionType.LessThan => " < ",
                ExpressionType.LessThanOrEqual => " <= ",
                ExpressionType.GreaterThan => " > ",
                _ => " >= "
            };
            if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, leftIndex, out var left)
                || !TryRenderDecodedAggregateOperand(visitor, analysis, operations, rightIndex, out var right))
                return false;
            sql = scalar.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                ? $"{left}{infix}{right}"
                : $"({left}{infix}{right})";
            return true;
        }
        if (scalar.Operand is { Kind: IrOperandKind.Column } && TypeFacts.IsBoolean(scalar.ResultType)
            && TryRenderDecodedString(visitor, operations, scalar, false, out var columnSql, typeof(bool)))
        {
            sql = visitor.Dialect.MakeBooleanValuePredicate(columnSql);
            return true;
        }
        return false;
    }

    private static bool TryRenderDecodedScalarOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var scalar = operations[operandIndex];
        var scalarIndex = operandIndex;
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            scalarIndex = child;
            scalar = operations[child];
        }
        if (TryRenderDecodedPositionalParameter(visitor, scalar.Operand, out sql))
            return true;
        if (scalar.NodeType == ExpressionType.Call
            && scalar.Symbol is MethodInfo nestedMethod
            && scalar.HasCallReceiver
            && scalar.CallOperands is { Length: >= 1 } nestedArguments
            && TryRenderDecodedProviderScalarCall(visitor, analysis, operations, nestedMethod, nestedArguments, out sql))
            return true;
        if (scalar.Operand is { Kind: IrOperandKind.Literal, LiteralValue: not null } &&
            Nullable.GetUnderlyingType(scalar.ResultType) is { } underlying)
        {
            using var target = visitor.Clone();
            if (target.TryEmitValue(underlying, scalar.Operand.LiteralValue))
            {
                sql = target.ToString();
                return true;
            }
        }
        return TryRenderPureOperand(visitor, operations, scalar, out sql)
            || TryRenderDecodedScalarCaptureParameter(visitor, analysis, operations, scalarIndex, out sql);
    }

    private static bool TryRenderDecodedProviderScalarOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
        => TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql)
            || TryRenderDecodedScalarOperand(visitor, analysis, operations, operandIndex, out sql);

    private static bool TryRenderDecodedProviderScalarCall(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql,
        bool validateOnly = false, bool requireBatchedScalarCatalog = false)
    {
        sql = "";
        if (SessionInfoFunctionTranslator.TryRender(visitor, method, out sql))
            return true;
        if (UuidFunctionTranslator.TryRender(visitor, method, out sql))
            return true;
        if (TryRenderDecodedPostgresRangeCall(visitor, analysis, operations, method, callOperands, out sql, validateOnly))
            return true;
        if (TryRenderDecodedPostgresOrderedSetAggregate(visitor, analysis, operations, method, callOperands,
                out sql, validateOnly))
            return true;
        if (TryRenderDecodedPostgresVectorCall(visitor, analysis, operations, method, callOperands, out sql, validateOnly))
            return true;
        var declaring = method.DeclaringType;
        var directExtended = declaring == typeof(PostgresFunctions)
            && method.Name is nameof(PostgresFunctions.split_part)
                or nameof(PostgresFunctions.strpos)
                or nameof(PostgresFunctions.initcap)
                or nameof(PostgresFunctions.overlay)
                or nameof(PostgresFunctions.md5)
                or nameof(PostgresFunctions.regexp_replace)
                or nameof(PostgresFunctions.regexp_like)
                or nameof(PostgresFunctions.regexp_split_to_array)
                or nameof(PostgresFunctions.regexp_count)
                or nameof(PostgresFunctions.regexp_instr)
                or nameof(PostgresFunctions.regexp_substr)
                or nameof(PostgresFunctions.to_char)
                or nameof(PostgresFunctions.to_date)
                or nameof(PostgresFunctions.to_number)
                or nameof(PostgresFunctions.to_timestamp)
                or nameof(PostgresFunctions.timezone)
                or nameof(PostgresFunctions.make_time)
                or nameof(PostgresFunctions.make_timestamp)
                or nameof(PostgresFunctions.justify_days)
                or nameof(PostgresFunctions.justify_hours)
                or nameof(PostgresFunctions.age)
                or nameof(PostgresFunctions.current_setting)
                or nameof(PostgresFunctions.set_config);
        var directMath = declaring == typeof(PostgresFunctions)
            && method.Name is nameof(PostgresFunctions.asin)
                or nameof(PostgresFunctions.acos)
                or nameof(PostgresFunctions.atan)
                or nameof(PostgresFunctions.atan2)
                or nameof(PostgresFunctions.cbrt)
                or nameof(PostgresFunctions.sinh)
                or nameof(PostgresFunctions.cosh)
                or nameof(PostgresFunctions.tanh)
                or nameof(PostgresFunctions.asinh)
                or nameof(PostgresFunctions.acosh)
                or nameof(PostgresFunctions.atanh)
                or nameof(PostgresFunctions.random)
                or nameof(PostgresFunctions.log)
                or nameof(PostgresFunctions.gcd)
                or nameof(PostgresFunctions.lcm)
                or nameof(PostgresFunctions.factorial)
                or nameof(PostgresFunctions.width_bucket);
        var directKeyword = declaring == typeof(PostgresFunctions)
            && method.Name is nameof(PostgresFunctions.current_date)
                or nameof(PostgresFunctions.current_time)
                or nameof(PostgresFunctions.localtime)
                or nameof(PostgresFunctions.localtimestamp)
                or nameof(PostgresFunctions.current_role)
                or nameof(PostgresFunctions.current_catalog);
        var directTextSearch = declaring == typeof(PostgresFunctions)
            && method.Name is nameof(PostgresFunctions.to_tsvector)
                or nameof(PostgresFunctions.to_tsquery)
                or nameof(PostgresFunctions.plainto_tsquery)
                or nameof(PostgresFunctions.phraseto_tsquery)
                or nameof(PostgresFunctions.websearch_to_tsquery)
                or nameof(PostgresFunctions.ts_rank)
                or nameof(PostgresFunctions.ts_rank_cd)
                or nameof(PostgresFunctions.ts_headline)
                or nameof(PostgresFunctions.ts_match);
        var directSetseed = declaring == typeof(PostgresFunctions)
            && method.Name == nameof(PostgresFunctions.setseed);
        var directPostgresHelper = declaring == typeof(PostgresFunctions)
            && method.Name is nameof(PostgresFunctions.pg_typeof)
                or nameof(PostgresFunctions.make_interval)
                or nameof(PostgresFunctions.date_bin)
                or nameof(PostgresFunctions.nextval)
                or nameof(PostgresFunctions.setval)
                or nameof(PostgresFunctions.currval)
                or nameof(PostgresFunctions.lastval);
        var directVariadic = declaring == typeof(PostgresFunctions)
            && method.Name is nameof(PostgresFunctions.format)
                or nameof(PostgresFunctions.num_nulls)
                or nameof(PostgresFunctions.num_nonnulls);
        var directConcatWs = declaring == typeof(CommonFunctions)
            && method.Name == nameof(CommonFunctions.concat_ws);
        var directCrypto = declaring == typeof(PostgresFunctions)
            && method.Name is nameof(PostgresFunctions.digest)
                or nameof(PostgresFunctions.sha256)
                or nameof(PostgresFunctions.sha224)
                or nameof(PostgresFunctions.sha384)
                or nameof(PostgresFunctions.sha512);
        var directCrcBigint = declaring == typeof(PostgresFunctions)
            && method.Name is nameof(PostgresFunctions.crc32_bigint) or nameof(PostgresFunctions.crc32c_bigint);
        var directPostgresVersionedScalar = declaring == typeof(PostgresFunctions)
            && method.Name is nameof(PostgresFunctions.casefold) or nameof(PostgresFunctions.crc32)
                or nameof(PostgresFunctions.crc32c);
        var directErrorOnNull = declaring == typeof(PostgresFunctions)
            && method.Name == nameof(PostgresFunctions.error_on_null);
        var directTid = declaring == typeof(PostgresFunctions)
            && method.Name is nameof(PostgresFunctions.tid_block) or nameof(PostgresFunctions.tid_offset);
        var directAggregate = (declaring == typeof(CommonFunctions) || declaring == typeof(PostgresFunctions))
            && method.Name is nameof(PostgresFunctions.bool_and) or nameof(PostgresFunctions.bool_or)
                or nameof(PostgresFunctions.every) or nameof(PostgresFunctions.bit_and)
                or nameof(PostgresFunctions.bit_or) or nameof(PostgresFunctions.bit_xor)
                or nameof(CommonFunctions.corr) or nameof(CommonFunctions.covar_pop)
                or nameof(CommonFunctions.covar_samp) or nameof(PostgresFunctions.regr_slope)
                or nameof(PostgresFunctions.regr_intercept) or nameof(PostgresFunctions.regr_r2)
                or nameof(PostgresFunctions.regr_count) or nameof(PostgresFunctions.regr_avgx)
                or nameof(PostgresFunctions.regr_avgy) or nameof(PostgresFunctions.regr_sxx)
                or nameof(PostgresFunctions.regr_sxy) or nameof(PostgresFunctions.regr_syy)
                or nameof(PostgresFunctions.range_agg) or nameof(PostgresFunctions.range_intersect_agg);
        var directCommonVariabilityAggregate = declaring == typeof(CommonFunctions)
            && method.Name is nameof(CommonFunctions.stdev) or nameof(CommonFunctions.stdev_distinct)
                or nameof(CommonFunctions.stdevp) or nameof(CommonFunctions.stdevp_distinct)
                or nameof(CommonFunctions.var) or nameof(CommonFunctions.var_distinct)
                or nameof(CommonFunctions.varp) or nameof(CommonFunctions.varp_distinct);
        var directCommonAverageSumAggregate = declaring == typeof(CommonFunctions)
            && method.Name is nameof(CommonFunctions.avg) or nameof(CommonFunctions.avg_distinct)
                or nameof(CommonFunctions.sum) or nameof(CommonFunctions.sum_distinct);
        var directCommonCountAggregate = declaring == typeof(CommonFunctions)
            && method.Name is nameof(CommonFunctions.count) or nameof(CommonFunctions.count_distinct)
                or nameof(CommonFunctions.count_big) or nameof(CommonFunctions.count_big_distinct);
        var directCommonMinMaxAggregate = declaring == typeof(CommonFunctions)
            && method.Name is nameof(CommonFunctions.min) or nameof(CommonFunctions.max);
        var directStringAgg = declaring == typeof(CommonFunctions)
            && method.Name == nameof(CommonFunctions.string_agg);
        var directArrayAgg = declaring == typeof(PostgresFunctions)
            && method.Name == nameof(PostgresFunctions.array_agg);
        var directClickHouseAggregate =
            ((declaring == typeof(ClickHouseFunctions)
                && method.Name is nameof(ClickHouseFunctions.uniq) or nameof(ClickHouseFunctions.uniq_exact)
                    or nameof(ClickHouseFunctions.uniq_combined) or nameof(ClickHouseFunctions.uniq_hll12)
                    or nameof(ClickHouseFunctions.quantile) or nameof(ClickHouseFunctions.quantile_exact)
                    or nameof(ClickHouseFunctions.quantile_timing) or nameof(ClickHouseFunctions.median)
                    or nameof(ClickHouseFunctions.top_k) or nameof(ClickHouseFunctions.top_k_weighted)
                    or nameof(ClickHouseFunctions.group_array) or nameof(ClickHouseFunctions.group_uniq_array)
                    or nameof(ClickHouseFunctions.quantiles)
                    or nameof(ClickHouseFunctions.arg_min) or nameof(ClickHouseFunctions.arg_max)
                    or nameof(ClickHouseFunctions.any_last))
                || (declaring == typeof(CommonFunctions) && method.Name == nameof(CommonFunctions.any_agg)));
        var directClickHouseSequence = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.window_funnel)
                or nameof(ClickHouseFunctions.sequence_match)
                or nameof(ClickHouseFunctions.retention);
        var directDatePart = declaring == typeof(CommonFunctions)
            && method.Name is nameof(CommonFunctions.extract) or nameof(CommonFunctions.date_part);
        var directFullText = declaring == typeof(CommonFunctions)
            && method.Name is nameof(CommonFunctions.contains) or nameof(CommonFunctions.freetext);
        var directPortableBinary = declaring == typeof(CommonFunctions)
            && method.Name is nameof(CommonFunctions.base64_encode) or nameof(CommonFunctions.base64_decode)
                or nameof(CommonFunctions.crypt_gen_random);
        var directDateBuiltin = declaring == typeof(CommonFunctions)
            && method.Name is nameof(CommonFunctions.date_trunc) or nameof(CommonFunctions.date_add)
                or nameof(CommonFunctions.date_diff) or nameof(CommonFunctions.date_diff_big)
                or nameof(CommonFunctions.end_of_month) or nameof(CommonFunctions.date_from_parts);
        var directConditional = declaring == typeof(CommonFunctions)
            && method.Name is nameof(CommonFunctions.nullif) or nameof(CommonFunctions.greatest)
                or nameof(CommonFunctions.least) or nameof(CommonFunctions.iif);
        var directSqlServerStringScalar = declaring == typeof(SqlServerFunctions)
            && method.Name is nameof(SqlServerFunctions.patindex) or nameof(SqlServerFunctions.quotename)
                or nameof(SqlServerFunctions.soundex) or nameof(SqlServerFunctions.difference)
                or nameof(SqlServerFunctions.string_escape) or nameof(SqlServerFunctions.unicode)
                or nameof(SqlServerFunctions.nchar) or nameof(SqlServerFunctions.format)
                or nameof(SqlServerFunctions.stuff)
                or nameof(SqlServerFunctions.acos) or nameof(SqlServerFunctions.asin)
                or nameof(SqlServerFunctions.atan) or nameof(SqlServerFunctions.atn2)
                or nameof(SqlServerFunctions.sysdatetime) or nameof(SqlServerFunctions.sysdatetimeoffset)
                or nameof(SqlServerFunctions.sysutcdatetime) or nameof(SqlServerFunctions.newsequentialid)
                or nameof(SqlServerFunctions.current_request_id) or nameof(SqlServerFunctions.current_timezone)
                or nameof(SqlServerFunctions.current_timezone_id)
                or nameof(SqlServerFunctions.current_transaction_id)
                or nameof(SqlServerFunctions.publishingservername) or nameof(SqlServerFunctions.scope_identity)
                or nameof(SqlServerFunctions.xact_state) or nameof(SqlServerFunctions.rowcount_big)
                or nameof(SqlServerFunctions.min_active_rowversion)
                or nameof(SqlServerFunctions.col_length) or nameof(SqlServerFunctions.col_name)
                or nameof(SqlServerFunctions.ident_incr) or nameof(SqlServerFunctions.ident_seed)
                or nameof(SqlServerFunctions.ident_current) or nameof(SqlServerFunctions.index_col)
                or nameof(SqlServerFunctions.object_definition) or nameof(SqlServerFunctions.object_id)
                or nameof(SqlServerFunctions.object_name) or nameof(SqlServerFunctions.object_schema_name)
                or nameof(SqlServerFunctions.stats_date)
                or nameof(SqlServerFunctions.db_id) or nameof(SqlServerFunctions.db_name)
                or nameof(SqlServerFunctions.original_db_name)
                or nameof(SqlServerFunctions.schema_id) or nameof(SqlServerFunctions.schema_name)
                or nameof(SqlServerFunctions.type_id) or nameof(SqlServerFunctions.type_name)
                or nameof(SqlServerFunctions.filegroup_id) or nameof(SqlServerFunctions.filegroup_name)
                or nameof(SqlServerFunctions.file_id) or nameof(SqlServerFunctions.file_idex)
                or nameof(SqlServerFunctions.file_name)
                or nameof(SqlServerFunctions.getansinull) or nameof(SqlServerFunctions.parsename)
                or nameof(SqlServerFunctions.str)
                or nameof(SqlServerFunctions.isdate) or nameof(SqlServerFunctions.isnumeric)
                or nameof(SqlServerFunctions.parse) or nameof(SqlServerFunctions.try_parse)
                or nameof(SqlServerFunctions.datename) or nameof(SqlServerFunctions.date_bucket)
                or nameof(SqlServerFunctions.switchoffset) or nameof(SqlServerFunctions.todatetimeoffset)
                or nameof(SqlServerFunctions.smalldatetimefromparts)
                or nameof(SqlServerFunctions.datetimefromparts)
                or nameof(SqlServerFunctions.timefromparts)
                or nameof(SqlServerFunctions.datetime2fromparts)
                or nameof(SqlServerFunctions.datetimeoffsetfromparts)
                or nameof(SqlServerFunctions.json_array) or nameof(SqlServerFunctions.json_object)
                or nameof(SqlServerFunctions.json_arrayagg) or nameof(SqlServerFunctions.json_objectagg)
                or nameof(SqlServerFunctions.json_contains) or nameof(SqlServerFunctions.json_path_exists)
                or nameof(SqlServerFunctions.checksum) or nameof(SqlServerFunctions.binary_checksum)
                or nameof(SqlServerFunctions.formatmessage)
                or nameof(SqlServerFunctions.rand)
                or nameof(SqlServerFunctions.compress) or nameof(SqlServerFunctions.decompress)
                or nameof(SqlServerFunctions.hashbytes)
                or nameof(SqlServerFunctions.next_value_for) or nameof(SqlServerFunctions.nextval)
                or nameof(SqlServerFunctions.try_cast) or nameof(SqlServerFunctions.try_convert)
                or nameof(SqlServerFunctions.regexp_count) or nameof(SqlServerFunctions.regexp_substr)
                or nameof(SqlServerFunctions.regexp_instr)
                or nameof(SqlServerFunctions.edit_distance) or nameof(SqlServerFunctions.edit_distance_similarity)
                or nameof(SqlServerFunctions.jaro_winkler_distance)
                or nameof(SqlServerFunctions.jaro_winkler_similarity)
                or nameof(SqlServerFunctions.left_shift) or nameof(SqlServerFunctions.right_shift)
                or nameof(SqlServerFunctions.bit_count) or nameof(SqlServerFunctions.get_bit)
                or nameof(SqlServerFunctions.set_bit)
                or nameof(SqlServerFunctions.square);
        var directSqliteScalar = declaring == typeof(SqliteFunctions)
            && method.Name is nameof(SqliteFunctions.printf) or nameof(SqliteFunctions.format)
                or nameof(SqliteFunctions.hex) or nameof(SqliteFunctions.unhex)
                or nameof(SqliteFunctions.random) or nameof(SqliteFunctions.randomblob)
                or nameof(SqliteFunctions.quote) or nameof(SqliteFunctions.@typeof)
                or nameof(SqliteFunctions.glob) or nameof(SqliteFunctions.unicode)
                or nameof(SqliteFunctions.@char) or nameof(SqliteFunctions.octet_length)
                or nameof(SqliteFunctions.ifnull) or nameof(SqliteFunctions.@if)
                or nameof(SqliteFunctions.soundex)
                or nameof(SqliteFunctions.json) or nameof(SqliteFunctions.jsonb)
                or nameof(SqliteFunctions.json_extract) or nameof(SqliteFunctions.json_get)
                or nameof(SqliteFunctions.json_get_text) or nameof(SqliteFunctions.json_array)
                or nameof(SqliteFunctions.json_object) or nameof(SqliteFunctions.json_insert)
                or nameof(SqliteFunctions.json_replace) or nameof(SqliteFunctions.json_set)
                or nameof(SqliteFunctions.json_array_insert) or nameof(SqliteFunctions.json_patch)
                or nameof(SqliteFunctions.json_pretty) or nameof(SqliteFunctions.json_quote)
                or nameof(SqliteFunctions.json_remove) or nameof(SqliteFunctions.json_type)
                or nameof(SqliteFunctions.json_valid)
                or nameof(SqliteFunctions.json_group_array) or nameof(SqliteFunctions.json_group_object)
                or nameof(SqliteFunctions.total)
                or nameof(SqliteFunctions.median) or nameof(SqliteFunctions.percentile)
                or nameof(SqliteFunctions.Match) or nameof(SqliteFunctions.FTS5bm25)
                or nameof(SqliteFunctions.Highlight) or nameof(SqliteFunctions.Snippet)
                or nameof(SqliteFunctions.Rank) or nameof(SqliteFunctions.RowId)
                or nameof(SqliteFunctions.FTS3Offsets) or nameof(SqliteFunctions.FTS3MatchInfo)
                or nameof(SqliteFunctions.FTS3Snippet)
                or nameof(SqliteFunctions.acos) or nameof(SqliteFunctions.acosh)
                or nameof(SqliteFunctions.asin) or nameof(SqliteFunctions.asinh)
                or nameof(SqliteFunctions.atan) or nameof(SqliteFunctions.atan2)
                or nameof(SqliteFunctions.atanh) or nameof(SqliteFunctions.cosh)
                or nameof(SqliteFunctions.log10) or nameof(SqliteFunctions.log2)
                or nameof(SqliteFunctions.mod) or nameof(SqliteFunctions.sinh)
                or nameof(SqliteFunctions.tanh) or nameof(SqliteFunctions.timediff)
                or nameof(SqliteFunctions.unixepoch) or nameof(SqliteFunctions.julianday);
        var directMySqlScalar = declaring == typeof(MySqlFunctions)
            && method.Name is nameof(MySqlFunctions.find_in_set)
                or nameof(MySqlFunctions.substring_index) or nameof(MySqlFunctions.format)
                or nameof(MySqlFunctions.str_to_date) or nameof(MySqlFunctions.date_format)
                or nameof(MySqlFunctions.from_unixtime) or nameof(MySqlFunctions.unix_timestamp)
                or nameof(MySqlFunctions.md5) or nameof(MySqlFunctions.sha1)
                or nameof(MySqlFunctions.sha2) or nameof(MySqlFunctions.inet_aton)
                or nameof(MySqlFunctions.inet_ntoa)
                or nameof(MySqlFunctions.bin) or nameof(MySqlFunctions.hex)
                or nameof(MySqlFunctions.oct) or nameof(MySqlFunctions.ord)
                or nameof(MySqlFunctions.quote) or nameof(MySqlFunctions.soundex)
                or nameof(MySqlFunctions.strcmp) or nameof(MySqlFunctions.to_base64)
                or nameof(MySqlFunctions.from_base64) or nameof(MySqlFunctions.unhex)
                or nameof(MySqlFunctions.conv) or nameof(MySqlFunctions.crc32)
                or nameof(MySqlFunctions.log2) or nameof(MySqlFunctions.rand)
                or nameof(MySqlFunctions.truncate) or nameof(MySqlFunctions.bit_count)
                or nameof(MySqlFunctions.bit_and) or nameof(MySqlFunctions.bit_or)
                or nameof(MySqlFunctions.bit_xor)
                or nameof(MySqlFunctions.field) or nameof(MySqlFunctions.elt)
                or nameof(MySqlFunctions.make_set) or nameof(MySqlFunctions.export_set)
                or nameof(MySqlFunctions.weight_string)
                or nameof(MySqlFunctions.get_format) or nameof(MySqlFunctions.name_const)
                or nameof(MySqlFunctions.column_default)
                or nameof(MySqlFunctions.json_arrayagg) or nameof(MySqlFunctions.json_objectagg)
                or nameof(MySqlFunctions.json_contains) or nameof(MySqlFunctions.json_depth)
                or nameof(MySqlFunctions.json_insert) or nameof(MySqlFunctions.json_keys)
                or nameof(MySqlFunctions.json_length) or nameof(MySqlFunctions.json_merge_patch)
                or nameof(MySqlFunctions.json_merge_preserve) or nameof(MySqlFunctions.json_overlaps)
                or nameof(MySqlFunctions.json_pretty) or nameof(MySqlFunctions.json_quote)
                or nameof(MySqlFunctions.json_remove) or nameof(MySqlFunctions.json_replace)
                or nameof(MySqlFunctions.json_schema_valid)
                or nameof(MySqlFunctions.json_schema_validation_report)
                or nameof(MySqlFunctions.json_set) or nameof(MySqlFunctions.json_storage_free)
                or nameof(MySqlFunctions.json_storage_size) or nameof(MySqlFunctions.json_type)
                or nameof(MySqlFunctions.json_array_append) or nameof(MySqlFunctions.json_array_insert)
                or nameof(MySqlFunctions.json_array) or nameof(MySqlFunctions.json_object)
                or nameof(MySqlFunctions.json_merge) or nameof(MySqlFunctions.json_contains_path)
                or nameof(MySqlFunctions.json_search) or nameof(MySqlFunctions.member_of)
                or nameof(MySqlFunctions.json_arrow) or nameof(MySqlFunctions.json_arrow_text)
                or nameof(MySqlFunctions.aes_encrypt) or nameof(MySqlFunctions.aes_decrypt)
                or nameof(MySqlFunctions.compress) or nameof(MySqlFunctions.uncompress)
                or nameof(MySqlFunctions.uncompressed_length) or nameof(MySqlFunctions.random_bytes)
                or nameof(MySqlFunctions.validate_password_strength)
                or nameof(MySqlFunctions.statement_digest) or nameof(MySqlFunctions.statement_digest_text)
                or nameof(MySqlFunctions.found_rows) or nameof(MySqlFunctions.last_insert_id)
                or nameof(MySqlFunctions.row_count) or nameof(MySqlFunctions.current_role)
                or nameof(MySqlFunctions.charset) or nameof(MySqlFunctions.collation)
                or nameof(MySqlFunctions.coercibility) or nameof(MySqlFunctions.benchmark)
                or nameof(MySqlFunctions.icu_version) or nameof(MySqlFunctions.uuid_short)
                or nameof(MySqlFunctions.is_uuid) or nameof(MySqlFunctions.sleep)
                or nameof(MySqlFunctions.grouping)
                or nameof(MySqlFunctions.regexp_substr) or nameof(MySqlFunctions.regexp_instr)
                or nameof(MySqlFunctions.regexp_replace) or nameof(MySqlFunctions.nvl)
                or nameof(MySqlFunctions.nvl2) or nameof(MySqlFunctions.add_months)
                or nameof(MySqlFunctions.months_between) or nameof(MySqlFunctions.to_char)
                or nameof(MySqlFunctions.to_date) or nameof(MySqlFunctions.to_number)
                or nameof(MySqlFunctions.kdf) or nameof(MySqlFunctions.xxh3)
                or nameof(MySqlFunctions.xxh32) or nameof(MySqlFunctions.json_detailed)
                or nameof(MySqlFunctions.json_compact) or nameof(MySqlFunctions.json_equals)
                or nameof(MySqlFunctions.json_normalize)
                or nameof(MySqlFunctions.next_value_for) or nameof(MySqlFunctions.nextval)
                or nameof(MySqlFunctions.setval) or nameof(MySqlFunctions.lastval)
                or nameof(MySqlFunctions.previous_value_for) or nameof(MySqlFunctions.rownum)
                or nameof(MySqlFunctions.binlog_gtid_pos)
                or nameof(MySqlFunctions.sformat) or nameof(MySqlFunctions.trim_oracle)
                or nameof(MySqlFunctions.natural_sort_key) or nameof(MySqlFunctions.lengthb)
                or nameof(MySqlFunctions.chr) or nameof(MySqlFunctions.json_loose)
                or nameof(MySqlFunctions.json_array_intersect)
                or nameof(MySqlFunctions.json_key_value)
                or nameof(MySqlFunctions.json_object_filter_keys)
                or nameof(MySqlFunctions.json_object_to_array)
                or nameof(MySqlFunctions.encode) or nameof(MySqlFunctions.decode)
                or nameof(MySqlFunctions.encrypt) or nameof(MySqlFunctions.des_encrypt)
                or nameof(MySqlFunctions.des_decrypt) or nameof(MySqlFunctions.old_password)
                or nameof(MySqlFunctions.column_create) or nameof(MySqlFunctions.column_add)
                or nameof(MySqlFunctions.column_delete) or nameof(MySqlFunctions.column_json)
                or nameof(MySqlFunctions.column_list) or nameof(MySqlFunctions.column_exists)
                or nameof(MySqlFunctions.column_check)
                or nameof(MySqlFunctions.wsrep_last_seen_gtid)
                or nameof(MySqlFunctions.wsrep_last_written_gtid)
                or nameof(MySqlFunctions.wsrep_sync_wait_upto_gtid)
                or nameof(MySqlFunctions.format_pico_time) or nameof(MySqlFunctions.decode_oracle)
                or nameof(MySqlFunctions.decode_histogram) or nameof(MySqlFunctions.crc32c)
                or nameof(MySqlFunctions.sys_guid)
                or nameof(MySqlFunctions.uuid_to_bin) or nameof(MySqlFunctions.bin_to_uuid)
                or nameof(MySqlFunctions.median) or nameof(MySqlFunctions.percentile)
                or nameof(MySqlFunctions.adddate) or nameof(MySqlFunctions.subdate)
                or nameof(MySqlFunctions.addtime) or nameof(MySqlFunctions.subtime)
                or nameof(MySqlFunctions.convert_tz) or nameof(MySqlFunctions.dayname)
                or nameof(MySqlFunctions.from_days) or nameof(MySqlFunctions.makedate)
                or nameof(MySqlFunctions.maketime) or nameof(MySqlFunctions.microsecond)
                or nameof(MySqlFunctions.monthname) or nameof(MySqlFunctions.period_add)
                or nameof(MySqlFunctions.period_diff) or nameof(MySqlFunctions.sec_to_time)
                or nameof(MySqlFunctions.time) or nameof(MySqlFunctions.time_format)
                or nameof(MySqlFunctions.time_to_sec) or nameof(MySqlFunctions.timediff)
                or nameof(MySqlFunctions.timestamp) or nameof(MySqlFunctions.to_days)
                or nameof(MySqlFunctions.to_seconds) or nameof(MySqlFunctions.yearweek);
        var directChoose = declaring == typeof(SqlServerFunctions)
            && method.Name == nameof(SqlServerFunctions.choose);
        var directClickHouseMultiIf = declaring == typeof(ClickHouseFunctions)
            && method.Name == nameof(ClickHouseFunctions.multi_if);
        var directClickHouseDateConversion = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.to_date) or nameof(ClickHouseFunctions.to_date_time)
                or nameof(ClickHouseFunctions.to_date32) or nameof(ClickHouseFunctions.to_year)
                or nameof(ClickHouseFunctions.to_quarter) or nameof(ClickHouseFunctions.to_month)
                or nameof(ClickHouseFunctions.to_day_of_month) or nameof(ClickHouseFunctions.to_day_of_week)
                or nameof(ClickHouseFunctions.to_day_of_year) or nameof(ClickHouseFunctions.to_hour)
                or nameof(ClickHouseFunctions.to_minute) or nameof(ClickHouseFunctions.to_second)
                or nameof(ClickHouseFunctions.to_start_of_year) or nameof(ClickHouseFunctions.to_start_of_quarter)
                or nameof(ClickHouseFunctions.to_start_of_month) or nameof(ClickHouseFunctions.to_start_of_week)
                or nameof(ClickHouseFunctions.to_start_of_day) or nameof(ClickHouseFunctions.to_start_of_hour)
                or nameof(ClickHouseFunctions.to_start_of_minute) or nameof(ClickHouseFunctions.to_start_of_second)
                or nameof(ClickHouseFunctions.to_monday) or nameof(ClickHouseFunctions.to_yyyymm)
                or nameof(ClickHouseFunctions.to_yyyymmdd) or nameof(ClickHouseFunctions.to_unix_timestamp);
        var directClickHouseBit = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.bit_and) or nameof(ClickHouseFunctions.bit_or)
                or nameof(ClickHouseFunctions.bit_xor) or nameof(ClickHouseFunctions.bit_not)
                or nameof(ClickHouseFunctions.bit_shift_left) or nameof(ClickHouseFunctions.bit_shift_right)
                or nameof(ClickHouseFunctions.bit_rotate_left) or nameof(ClickHouseFunctions.bit_rotate_right)
                or nameof(ClickHouseFunctions.bit_count) or nameof(ClickHouseFunctions.bit_test)
                or nameof(ClickHouseFunctions.bit_test_all) or nameof(ClickHouseFunctions.bit_test_any)
                or nameof(ClickHouseFunctions.bit_hamming_distance);
        var directClickHouseUrlIp = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.domain) or nameof(ClickHouseFunctions.protocol)
                or nameof(ClickHouseFunctions.path) or nameof(ClickHouseFunctions.query_string)
                or nameof(ClickHouseFunctions.fragment) or nameof(ClickHouseFunctions.port)
                or nameof(ClickHouseFunctions.cut_url_parameter) or nameof(ClickHouseFunctions.top_level_domain)
                or nameof(ClickHouseFunctions.encode_url_component) or nameof(ClickHouseFunctions.decode_url_component)
                or nameof(ClickHouseFunctions.encode_url_form_component)
                or nameof(ClickHouseFunctions.decode_url_form_component)
                or nameof(ClickHouseFunctions.domain_without_www)
                or nameof(ClickHouseFunctions.first_significant_subdomain)
                or nameof(ClickHouseFunctions.first_significant_subdomain_custom)
                or nameof(ClickHouseFunctions.path_full)
                or nameof(ClickHouseFunctions.query_string_and_fragment)
                or nameof(ClickHouseFunctions.cut_www) or nameof(ClickHouseFunctions.cut_query_string)
                or nameof(ClickHouseFunctions.cut_fragment)
                or nameof(ClickHouseFunctions.cut_query_string_and_fragment)
                or nameof(ClickHouseFunctions.cut_to_first_significant_subdomain)
                or nameof(ClickHouseFunctions.cut_to_first_significant_subdomain_with_www)
                or nameof(ClickHouseFunctions.cut_to_first_significant_subdomain_custom)
                or nameof(ClickHouseFunctions.cut_to_first_significant_subdomain_custom_with_www)
                or nameof(ClickHouseFunctions.url_hierarchy) or nameof(ClickHouseFunctions.url_path_hierarchy)
                or nameof(ClickHouseFunctions.extract_url_parameter)
                or nameof(ClickHouseFunctions.extract_url_parameter_names)
                or nameof(ClickHouseFunctions.ipv4_num_to_string)
                or nameof(ClickHouseFunctions.ipv4_num_to_string_class_c)
                or nameof(ClickHouseFunctions.ipv4_string_to_num)
                or nameof(ClickHouseFunctions.ipv4_string_to_num_or_default)
                or nameof(ClickHouseFunctions.ipv4_string_to_num_or_null)
                or nameof(ClickHouseFunctions.ipv6_num_to_string)
                or nameof(ClickHouseFunctions.ipv6_string_to_num)
                or nameof(ClickHouseFunctions.ipv6_string_to_num_or_default)
                or nameof(ClickHouseFunctions.ipv6_string_to_num_or_null)
                or nameof(ClickHouseFunctions.cut_ipv6) or nameof(ClickHouseFunctions.is_ipv4_string)
                or nameof(ClickHouseFunctions.is_ipv6_string)
                or nameof(ClickHouseFunctions.is_ip_address_in_range)
                or nameof(ClickHouseFunctions.to_ipv4) or nameof(ClickHouseFunctions.to_ipv6)
                or nameof(ClickHouseFunctions.ipv4_to_ipv6)
                or nameof(ClickHouseFunctions.ipv4_cidr_to_range)
                or nameof(ClickHouseFunctions.ipv6_cidr_to_range);
        var directClickHouseHash = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.md5) or nameof(ClickHouseFunctions.sha1)
                or nameof(ClickHouseFunctions.sha256) or nameof(ClickHouseFunctions.sha512)
                or nameof(ClickHouseFunctions.xx_hash32) or nameof(ClickHouseFunctions.xx_hash64)
                or nameof(ClickHouseFunctions.xxh3) or nameof(ClickHouseFunctions.city_hash64)
                or nameof(ClickHouseFunctions.sip_hash64) or nameof(ClickHouseFunctions.sip_hash128)
                or nameof(ClickHouseFunctions.murmur_hash2_32) or nameof(ClickHouseFunctions.murmur_hash2_64)
                or nameof(ClickHouseFunctions.murmur_hash3_32) or nameof(ClickHouseFunctions.murmur_hash3_64)
                or nameof(ClickHouseFunctions.murmur_hash3_128)
                or nameof(ClickHouseFunctions.sha224) or nameof(ClickHouseFunctions.sha384)
                or nameof(ClickHouseFunctions.sha512_256) or nameof(ClickHouseFunctions.blake3)
                or nameof(ClickHouseFunctions.md4) or nameof(ClickHouseFunctions.ripemd160)
                or nameof(ClickHouseFunctions.keccak256)
                or nameof(ClickHouseFunctions.farm_hash64) or nameof(ClickHouseFunctions.metro_hash64)
                or nameof(ClickHouseFunctions.java_hash) or nameof(ClickHouseFunctions.hive_hash)
                or nameof(ClickHouseFunctions.half_md5) or nameof(ClickHouseFunctions.url_hash)
                or nameof(ClickHouseFunctions.wy_hash64)
                or nameof(ClickHouseFunctions.int_hash32) or nameof(ClickHouseFunctions.int_hash64)
                or nameof(ClickHouseFunctions.ngram_min_hash) or nameof(ClickHouseFunctions.ngram_min_hash_arg)
                or nameof(ClickHouseFunctions.ngram_sim_hash)
                or nameof(ClickHouseFunctions.word_shingle_min_hash)
                or nameof(ClickHouseFunctions.word_shingle_min_hash_arg)
                or nameof(ClickHouseFunctions.word_shingle_sim_hash);
        var directClickHouseNumeric = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.log2) or nameof(ClickHouseFunctions.cbrt)
                or nameof(ClickHouseFunctions.exp2) or nameof(ClickHouseFunctions.exp10)
                or nameof(ClickHouseFunctions.erf) or nameof(ClickHouseFunctions.erfc)
                or nameof(ClickHouseFunctions.lgamma) or nameof(ClickHouseFunctions.tgamma)
                or nameof(ClickHouseFunctions.gcd) or nameof(ClickHouseFunctions.lcm)
                or nameof(ClickHouseFunctions.is_finite) or nameof(ClickHouseFunctions.is_infinite)
                or nameof(ClickHouseFunctions.is_nan) or nameof(ClickHouseFunctions.hypot)
                or nameof(ClickHouseFunctions.int_div) or nameof(ClickHouseFunctions.int_exp2)
                or nameof(ClickHouseFunctions.int_exp10) or nameof(ClickHouseFunctions.sigmoid)
                or nameof(ClickHouseFunctions.sqr);
        var directClickHouseRounding = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.round_age) or nameof(ClickHouseFunctions.round_bankers)
                or nameof(ClickHouseFunctions.round_down) or nameof(ClickHouseFunctions.round_duration)
                or nameof(ClickHouseFunctions.round_to_exp2);
        var directClickHouseDateTime = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.make_date) or nameof(ClickHouseFunctions.make_date32)
                or nameof(ClickHouseFunctions.make_date_time) or nameof(ClickHouseFunctions.now64)
                or nameof(ClickHouseFunctions.now_in_block) or nameof(ClickHouseFunctions.time_slot)
                or nameof(ClickHouseFunctions.time_slots)
                or nameof(ClickHouseFunctions.to_start_of_fifteen_minutes)
                or nameof(ClickHouseFunctions.to_start_of_five_minutes)
                or nameof(ClickHouseFunctions.to_start_of_ten_minutes)
                or nameof(ClickHouseFunctions.to_start_of_interval)
                or nameof(ClickHouseFunctions.to_iso_year) or nameof(ClickHouseFunctions.to_week)
                or nameof(ClickHouseFunctions.to_year_week) or nameof(ClickHouseFunctions.to_last_day_of_week)
                or nameof(ClickHouseFunctions.to_days_in_month)
                or nameof(ClickHouseFunctions.to_modified_julian_day)
                or nameof(ClickHouseFunctions.age) or nameof(ClickHouseFunctions.date_name)
                or nameof(ClickHouseFunctions.server_timezone) or nameof(ClickHouseFunctions.timezone_of)
                or nameof(ClickHouseFunctions.timezone_offset) or nameof(ClickHouseFunctions.to_time)
                or nameof(ClickHouseFunctions.timestamp) or nameof(ClickHouseFunctions.from_unix_timestamp)
                or nameof(ClickHouseFunctions.from_unix_timestamp64_milli)
                or nameof(ClickHouseFunctions.from_unix_timestamp64_micro);
        var directClickHouseEncoding = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.bin) or nameof(ClickHouseFunctions.unbin)
                or nameof(ClickHouseFunctions.base32_encode) or nameof(ClickHouseFunctions.base32_decode)
                or nameof(ClickHouseFunctions.base58_encode) or nameof(ClickHouseFunctions.base58_decode)
                or nameof(ClickHouseFunctions.base64_url_encode) or nameof(ClickHouseFunctions.base64_url_decode)
                or nameof(ClickHouseFunctions.bech32_encode) or nameof(ClickHouseFunctions.bech32_decode)
                or nameof(ClickHouseFunctions.bitmask_to_array) or nameof(ClickHouseFunctions.bitmask_to_list)
                or nameof(ClickHouseFunctions.bit_positions_to_array)
                or nameof(ClickHouseFunctions.sqid_encode) or nameof(ClickHouseFunctions.sqid_decode)
                or nameof(ClickHouseFunctions.hilbert_encode) or nameof(ClickHouseFunctions.hilbert_decode)
                or nameof(ClickHouseFunctions.morton_encode) or nameof(ClickHouseFunctions.morton_decode)
                or nameof(ClickHouseFunctions.hex) or nameof(ClickHouseFunctions.unhex)
                or nameof(ClickHouseFunctions.base64_encode) or nameof(ClickHouseFunctions.base64_decode);
        var directClickHouseUuid = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.uuid_num_to_string)
                or nameof(ClickHouseFunctions.uuid_string_to_num) or nameof(ClickHouseFunctions.uuid_to_num)
                or nameof(ClickHouseFunctions.uuid_v7_to_datetime) or nameof(ClickHouseFunctions.to_uuid)
                or nameof(ClickHouseFunctions.to_uuid_or_default) or nameof(ClickHouseFunctions.to_uuid_or_null)
                or nameof(ClickHouseFunctions.ulid_string_to_datetime)
                or nameof(ClickHouseFunctions.generate_snowflake_id)
                or nameof(ClickHouseFunctions.date_time_to_snowflake_id)
                or nameof(ClickHouseFunctions.date_time64_to_snowflake_id)
                or nameof(ClickHouseFunctions.date_time_to_uuid_v7)
                or nameof(ClickHouseFunctions.snowflake_id_to_date_time)
                or nameof(ClickHouseFunctions.snowflake_id_to_date_time64);
        var directClickHouseString = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.overlay) or nameof(ClickHouseFunctions.initcap)
                or nameof(ClickHouseFunctions.soundex) or nameof(ClickHouseFunctions.edit_distance)
                or nameof(ClickHouseFunctions.jaro_similarity)
                or nameof(ClickHouseFunctions.byte_hamming_distance)
                or nameof(ClickHouseFunctions.substring_index)
                or nameof(ClickHouseFunctions.count_substrings)
                or nameof(ClickHouseFunctions.extract_groups)
                or nameof(ClickHouseFunctions.normalize_utf8_nfc)
                or nameof(ClickHouseFunctions.normalize_utf8_nfd)
                or nameof(ClickHouseFunctions.normalize_utf8_nfkc)
                or nameof(ClickHouseFunctions.normalize_utf8_nfkd);
        var directClickHouseStringExtra = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.lower_utf8) or nameof(ClickHouseFunctions.upper_utf8)
                or nameof(ClickHouseFunctions.trim_left) or nameof(ClickHouseFunctions.trim_right)
                or nameof(ClickHouseFunctions.trim_both)
                or nameof(ClickHouseFunctions.replace_regexp_one)
                or nameof(ClickHouseFunctions.replace_regexp_all)
                or nameof(ClickHouseFunctions.match) or nameof(ClickHouseFunctions.extract)
                or nameof(ClickHouseFunctions.extract_all)
                or nameof(ClickHouseFunctions.split_by_string) or nameof(ClickHouseFunctions.split_by_regexp)
                or nameof(ClickHouseFunctions.split_by_whitespace)
                or nameof(ClickHouseFunctions.format_date_time) or nameof(ClickHouseFunctions.parse_date_time)
                or nameof(ClickHouseFunctions.parse_date_time_best_effort)
                or nameof(ClickHouseFunctions.now) or nameof(ClickHouseFunctions.today)
                or nameof(ClickHouseFunctions.yesterday);
        var directClickHouseReinterpret = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.reinterpret_as_uint8)
                or nameof(ClickHouseFunctions.reinterpret_as_uint16)
                or nameof(ClickHouseFunctions.reinterpret_as_uint32)
                or nameof(ClickHouseFunctions.reinterpret_as_uint64)
                or nameof(ClickHouseFunctions.reinterpret_as_int8)
                or nameof(ClickHouseFunctions.reinterpret_as_int16)
                or nameof(ClickHouseFunctions.reinterpret_as_int32)
                or nameof(ClickHouseFunctions.reinterpret_as_int64)
                or nameof(ClickHouseFunctions.reinterpret_as_float32)
                or nameof(ClickHouseFunctions.reinterpret_as_float64)
                or nameof(ClickHouseFunctions.reinterpret_as_date)
                or nameof(ClickHouseFunctions.reinterpret_as_date_time)
                or nameof(ClickHouseFunctions.reinterpret_as_string)
                or nameof(ClickHouseFunctions.reinterpret_as_fixed_string)
                or nameof(ClickHouseFunctions.reinterpret_as_uuid);
        var directClickHouseConversion = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.to_int8) or nameof(ClickHouseFunctions.to_int8_or_null)
                or nameof(ClickHouseFunctions.to_int8_or_default)
                or nameof(ClickHouseFunctions.to_int16) or nameof(ClickHouseFunctions.to_int16_or_null)
                or nameof(ClickHouseFunctions.to_int16_or_default)
                or nameof(ClickHouseFunctions.to_int32) or nameof(ClickHouseFunctions.to_int32_or_null)
                or nameof(ClickHouseFunctions.to_int32_or_default)
                or nameof(ClickHouseFunctions.to_int64) or nameof(ClickHouseFunctions.to_int64_or_null)
                or nameof(ClickHouseFunctions.to_int64_or_default)
                or nameof(ClickHouseFunctions.to_uint8) or nameof(ClickHouseFunctions.to_uint8_or_null)
                or nameof(ClickHouseFunctions.to_uint8_or_default)
                or nameof(ClickHouseFunctions.to_uint16) or nameof(ClickHouseFunctions.to_uint16_or_null)
                or nameof(ClickHouseFunctions.to_uint16_or_default)
                or nameof(ClickHouseFunctions.to_uint32) or nameof(ClickHouseFunctions.to_uint32_or_null)
                or nameof(ClickHouseFunctions.to_uint32_or_default)
                or nameof(ClickHouseFunctions.to_uint64) or nameof(ClickHouseFunctions.to_uint64_or_null)
                or nameof(ClickHouseFunctions.to_uint64_or_default)
                or nameof(ClickHouseFunctions.to_float32) or nameof(ClickHouseFunctions.to_float32_or_null)
                or nameof(ClickHouseFunctions.to_float32_or_default)
                or nameof(ClickHouseFunctions.to_float64) or nameof(ClickHouseFunctions.to_float64_or_null)
                or nameof(ClickHouseFunctions.to_float64_or_default)
                or nameof(ClickHouseFunctions.to_decimal32) or nameof(ClickHouseFunctions.to_decimal32_or_null)
                or nameof(ClickHouseFunctions.to_decimal32_or_default)
                or nameof(ClickHouseFunctions.to_decimal64) or nameof(ClickHouseFunctions.to_decimal64_or_null)
                or nameof(ClickHouseFunctions.to_decimal64_or_default)
                or nameof(ClickHouseFunctions.to_string) or nameof(ClickHouseFunctions.to_bool)
                or nameof(ClickHouseFunctions.to_fixed_string) or nameof(ClickHouseFunctions.to_low_cardinality)
                or nameof(ClickHouseFunctions.accurate_cast_int8) or nameof(ClickHouseFunctions.accurate_cast_int8_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_int8_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_int16) or nameof(ClickHouseFunctions.accurate_cast_int16_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_int16_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_int32) or nameof(ClickHouseFunctions.accurate_cast_int32_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_int32_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_int64) or nameof(ClickHouseFunctions.accurate_cast_int64_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_int64_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_uint8) or nameof(ClickHouseFunctions.accurate_cast_uint8_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_uint8_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_uint16) or nameof(ClickHouseFunctions.accurate_cast_uint16_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_uint16_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_uint32) or nameof(ClickHouseFunctions.accurate_cast_uint32_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_uint32_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_uint64) or nameof(ClickHouseFunctions.accurate_cast_uint64_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_uint64_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_float32) or nameof(ClickHouseFunctions.accurate_cast_float32_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_float32_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_float64) or nameof(ClickHouseFunctions.accurate_cast_float64_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_float64_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_decimal32) or nameof(ClickHouseFunctions.accurate_cast_decimal32_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_decimal32_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_decimal64) or nameof(ClickHouseFunctions.accurate_cast_decimal64_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_decimal64_or_default);
        var directClickHouseBitmapMap = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.group_bitmap)
                or nameof(ClickHouseFunctions.group_bitmap_and) or nameof(ClickHouseFunctions.group_bitmap_or)
                or nameof(ClickHouseFunctions.group_bitmap_xor) or nameof(ClickHouseFunctions.sum_map)
                or nameof(ClickHouseFunctions.sum_map_filtered) or nameof(ClickHouseFunctions.generate_ulid);
        var directClickHouseArraySet = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.array_concat) or nameof(ClickHouseFunctions.array_except)
                or nameof(ClickHouseFunctions.array_flatten) or nameof(ClickHouseFunctions.array_intersect)
                or nameof(ClickHouseFunctions.array_union) or nameof(ClickHouseFunctions.array_uniq)
                or nameof(ClickHouseFunctions.array_symmetric_difference);
        var directClickHouseTuple = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.tuple_concat) or nameof(ClickHouseFunctions.tuple_names)
                or nameof(ClickHouseFunctions.flatten_tuple)
                or nameof(ClickHouseFunctions.tuple_to_name_value_pairs)
                or nameof(ClickHouseFunctions.tuple_plus) or nameof(ClickHouseFunctions.tuple_minus)
                or nameof(ClickHouseFunctions.tuple_multiply) or nameof(ClickHouseFunctions.tuple_divide)
                or nameof(ClickHouseFunctions.tuple_hamming_distance) or nameof(ClickHouseFunctions.dot_product);
        var directClickHouseMap = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.map) or nameof(ClickHouseFunctions.map_add)
                or nameof(ClickHouseFunctions.map_concat) or nameof(ClickHouseFunctions.map_contains_key)
                or nameof(ClickHouseFunctions.map_contains_value) or nameof(ClickHouseFunctions.map_keys)
                or nameof(ClickHouseFunctions.map_values) or nameof(ClickHouseFunctions.map_subtract)
                or nameof(ClickHouseFunctions.map_update) or nameof(ClickHouseFunctions.map_reverse_sort)
                or nameof(ClickHouseFunctions.map_partial_sort) or nameof(ClickHouseFunctions.map_from_arrays)
                or nameof(ClickHouseFunctions.map_populate_series)
                or nameof(ClickHouseFunctions.extract_key_value_pairs)
                or nameof(ClickHouseFunctions.map_sort)
                or nameof(ClickHouseFunctions.map_filter) or nameof(ClickHouseFunctions.map_apply)
                or nameof(ClickHouseFunctions.map_all) or nameof(ClickHouseFunctions.map_exists);
        var directClickHouseHigherOrderArray = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.array_map) or nameof(ClickHouseFunctions.array_filter)
                or nameof(ClickHouseFunctions.array_exists) or nameof(ClickHouseFunctions.array_all)
                or nameof(ClickHouseFunctions.array_count) or nameof(ClickHouseFunctions.array_first)
                or nameof(ClickHouseFunctions.array_first_index) or nameof(ClickHouseFunctions.array_last)
                or nameof(ClickHouseFunctions.array_last_index) or nameof(ClickHouseFunctions.array_fill)
                or nameof(ClickHouseFunctions.array_reverse_fill) or nameof(ClickHouseFunctions.array_split)
                or nameof(ClickHouseFunctions.array_reverse_split) or nameof(ClickHouseFunctions.array_fold);
        var directClickHouseBranch = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.when) or nameof(ClickHouseFunctions.otherwise);
        var directClickHouseCatalogue = declaring == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.entropy)
                or nameof(ClickHouseFunctions.first_value)
                or nameof(ClickHouseFunctions.last_value)
                or nameof(ClickHouseFunctions.max_intersections)
                or nameof(ClickHouseFunctions.max_intersections_position)
                or nameof(ClickHouseFunctions.simple_linear_regression)
                or nameof(ClickHouseFunctions.delta_sum)
                or nameof(ClickHouseFunctions.delta_sum_timestamp)
                or nameof(ClickHouseFunctions.gini)
                or nameof(ClickHouseFunctions.skew_pop)
                or nameof(ClickHouseFunctions.skew_samp)
                or nameof(ClickHouseFunctions.kurt_pop)
                or nameof(ClickHouseFunctions.kurt_samp)
                or nameof(ClickHouseFunctions.rank_corr)
                or nameof(ClickHouseFunctions.contingency)
                or nameof(ClickHouseFunctions.cramers_v)
                or nameof(ClickHouseFunctions.cramers_v_bias_corrected)
                or nameof(ClickHouseFunctions.theils_u)
                or nameof(ClickHouseFunctions.welch_t_test)
                or nameof(ClickHouseFunctions.student_t_test)
                or nameof(ClickHouseFunctions.student_t_test_one_sample)
                or nameof(ClickHouseFunctions.mann_whitney_u_test)
                or nameof(ClickHouseFunctions.kolmogorov_smirnov_test)
                or nameof(ClickHouseFunctions.analysis_of_variance)
                or nameof(ClickHouseFunctions.any_heavy)
                or nameof(ClickHouseFunctions.sum_count)
                or nameof(ClickHouseFunctions.sum_kahan)
                or nameof(ClickHouseFunctions.group_array_moving_avg)
                or nameof(ClickHouseFunctions.group_array_moving_sum)
                or nameof(ClickHouseFunctions.quantile_tdigest)
                or nameof(ClickHouseFunctions.quantile_gk)
                or nameof(ClickHouseFunctions.quantile_dd)
                or nameof(ClickHouseFunctions.quantile_bfloat16)
                or nameof(ClickHouseFunctions.quantile_prometheus_histogram)
                or nameof(ClickHouseFunctions.approx_top_k)
                or nameof(ClickHouseFunctions.approx_top_sum)
                or nameof(ClickHouseFunctions.uniq_up_to)
                or nameof(ClickHouseFunctions.histogram)
                or nameof(ClickHouseFunctions.mean_z_test)
                or nameof(ClickHouseFunctions.group_array_sorted)
                or nameof(ClickHouseFunctions.group_array_last)
                or nameof(ClickHouseFunctions.quantiles_exact)
                or nameof(ClickHouseFunctions.quantiles_exact_low)
                or nameof(ClickHouseFunctions.quantiles_exact_high)
                or nameof(ClickHouseFunctions.quantiles_exact_weighted)
                or nameof(ClickHouseFunctions.quantiles_timing)
                or nameof(ClickHouseFunctions.quantiles_tdigest)
                or nameof(ClickHouseFunctions.quantiles_bfloat16)
                or nameof(ClickHouseFunctions.quantiles_dd)
                or nameof(ClickHouseFunctions.quantiles_gk)
                or nameof(ClickHouseFunctions.quantiles_prometheus_histogram)
                or nameof(ClickHouseFunctions.group_concat)
                or nameof(ClickHouseFunctions.group_array_sample)
                or nameof(ClickHouseFunctions.group_array_insert_at)
                or nameof(ClickHouseFunctions.time_series_group_sum)
                or nameof(ClickHouseFunctions.time_series_group_rate_sum)
                or nameof(ClickHouseFunctions.time_series_instant_rate_to_grid)
                or nameof(ClickHouseFunctions.time_series_rate_to_grid)
                or nameof(ClickHouseFunctions.time_series_resample_to_grid_with_staleness)
                or nameof(ClickHouseFunctions.sequence_count)
                or nameof(ClickHouseFunctions.sequence_match_events)
                or nameof(ClickHouseFunctions.sequence_next_node)
                or nameof(ClickHouseFunctions.group_format)
                or nameof(ClickHouseFunctions.max_map)
                or nameof(ClickHouseFunctions.min_map)
                or nameof(ClickHouseFunctions.group_array_intersect)
                or nameof(ClickHouseFunctions.sparkbar);
        var directSqlServerAggregate = declaring == typeof(SqlServerFunctions)
            && method.Name is nameof(SqlServerFunctions.product)
                or nameof(SqlServerFunctions.approx_count_distinct)
                or nameof(SqlServerFunctions.checksum_agg)
                or nameof(SqlServerFunctions.grouping_id)
                or nameof(SqlServerFunctions.approx_percentile_cont)
                or nameof(SqlServerFunctions.approx_percentile_disc);
        var crossProvider = (declaring == typeof(CommonFunctions) || declaring == typeof(PostgresFunctions))
            && method.Name is nameof(CommonFunctions.left)
                or nameof(CommonFunctions.right)
                or nameof(CommonFunctions.lpad)
                or nameof(CommonFunctions.rpad)
                or nameof(CommonFunctions.repeat)
                or nameof(CommonFunctions.reverse)
                or nameof(CommonFunctions.space)
                or nameof(CommonFunctions.translate)
                or nameof(CommonFunctions.ascii)
                or nameof(CommonFunctions.@char)
                or nameof(CommonFunctions.bit_length)
                or nameof(CommonFunctions.octet_length)
                or nameof(CommonFunctions.cot)
                or nameof(CommonFunctions.degrees)
                or nameof(CommonFunctions.radians)
                or nameof(CommonFunctions.pi)
                or nameof(PostgresFunctions.starts_with)
                or nameof(PostgresFunctions.to_ascii)
                or nameof(PostgresFunctions.to_hex)
                or nameof(PostgresFunctions.to_oct)
                or nameof(PostgresFunctions.to_bin)
                or nameof(PostgresFunctions.btrim)
                or nameof(PostgresFunctions.ltrim)
                or nameof(PostgresFunctions.rtrim)
                or nameof(PostgresFunctions.parse_ident)
                or nameof(PostgresFunctions.quote_ident)
                or nameof(PostgresFunctions.quote_literal)
                or nameof(PostgresFunctions.quote_nullable)
                or nameof(PostgresFunctions.unistr)
                or nameof(PostgresFunctions.convert_to)
                or nameof(PostgresFunctions.decode)
                or nameof(PostgresFunctions.regexp_match)
                or nameof(PostgresFunctions.normalize)
                or nameof(PostgresFunctions.scale)
                or nameof(PostgresFunctions.min_scale)
                or nameof(PostgresFunctions.trim_scale)
                or nameof(PostgresFunctions.div)
                or nameof(PostgresFunctions.erf)
                or nameof(PostgresFunctions.erfc)
                or nameof(PostgresFunctions.random_normal)
                or nameof(PostgresFunctions.acosd)
                or nameof(PostgresFunctions.asind)
                or nameof(PostgresFunctions.atand)
                or nameof(PostgresFunctions.atan2d)
                or nameof(PostgresFunctions.cosd)
                or nameof(PostgresFunctions.cotd)
                or nameof(PostgresFunctions.sind)
                or nameof(PostgresFunctions.tand)
                or nameof(PostgresFunctions.convert_from)
                or nameof(PostgresFunctions.encode)
                or nameof(PostgresFunctions.get_bit)
                or nameof(PostgresFunctions.set_bit)
                or nameof(PostgresFunctions.get_byte)
                or nameof(PostgresFunctions.set_byte)
                or nameof(PostgresFunctions.bit_count)
                or nameof(PostgresFunctions.clock_timestamp)
                or nameof(PostgresFunctions.statement_timestamp)
                or nameof(PostgresFunctions.transaction_timestamp)
                or nameof(PostgresFunctions.timeofday)
                or nameof(PostgresFunctions.isfinite)
                or nameof(PostgresFunctions.uuid_extract_timestamp)
                or nameof(PostgresFunctions.uuid_extract_version)
                or nameof(PostgresFunctions.current_schemas)
                or nameof(PostgresFunctions.date_subtract)
                or nameof(PostgresFunctions.justify_interval)
                or nameof(PostgresFunctions.make_timestamptz)
                or nameof(PostgresFunctions.pg_postmaster_start_time)
                or nameof(PostgresFunctions.pg_current_logfile)
                or nameof(PostgresFunctions.pg_conf_load_time)
                or nameof(PostgresFunctions.pg_jit_available)
                or nameof(PostgresFunctions.pg_my_temp_schema)
                or nameof(PostgresFunctions.pg_is_other_temp_schema)
                or nameof(PostgresFunctions.pg_notification_queue_usage)
                or nameof(PostgresFunctions.pg_blocking_pids)
                or nameof(PostgresFunctions.pg_safe_snapshot_blocking_pids)
                or nameof(PostgresFunctions.pg_trigger_depth)
                or nameof(PostgresFunctions.pg_collation_is_visible)
                or nameof(PostgresFunctions.pg_conversion_is_visible)
                or nameof(PostgresFunctions.pg_function_is_visible)
                or nameof(PostgresFunctions.pg_opclass_is_visible)
                or nameof(PostgresFunctions.pg_operator_is_visible)
                or nameof(PostgresFunctions.pg_opfamily_is_visible)
                or nameof(PostgresFunctions.pg_statistics_obj_is_visible)
                or nameof(PostgresFunctions.pg_table_is_visible)
                or nameof(PostgresFunctions.pg_ts_config_is_visible)
                or nameof(PostgresFunctions.pg_ts_dict_is_visible)
                or nameof(PostgresFunctions.pg_ts_parser_is_visible)
                or nameof(PostgresFunctions.pg_ts_template_is_visible)
                or nameof(PostgresFunctions.pg_type_is_visible)
                or nameof(PostgresFunctions.pg_char_to_encoding)
                or nameof(PostgresFunctions.pg_encoding_to_char)
                or nameof(PostgresFunctions.pg_basetype)
                or nameof(PostgresFunctions.pg_describe_object)
                or nameof(PostgresFunctions.pg_tablespace_location)
                or nameof(PostgresFunctions.pg_settings_get_flags)
                or nameof(PostgresFunctions.pg_index_has_property)
                or nameof(PostgresFunctions.pg_indexam_has_property)
                or nameof(PostgresFunctions.pg_index_column_has_property)
                or nameof(PostgresFunctions.pg_input_is_valid)
                or nameof(PostgresFunctions.pg_get_serial_sequence)
                or nameof(PostgresFunctions.pg_get_function_arguments)
                or nameof(PostgresFunctions.pg_get_function_identity_arguments)
                or nameof(PostgresFunctions.pg_get_function_result)
                or nameof(PostgresFunctions.pg_get_functiondef)
                or nameof(PostgresFunctions.pg_get_indexdef)
                or nameof(PostgresFunctions.pg_get_partition_constraintdef)
                or nameof(PostgresFunctions.pg_get_partkeydef)
                or nameof(PostgresFunctions.pg_get_ruledef)
                or nameof(PostgresFunctions.pg_get_statisticsobjdef)
                or nameof(PostgresFunctions.pg_get_triggerdef)
                or nameof(PostgresFunctions.pg_get_userbyid)
                or nameof(PostgresFunctions.pg_get_viewdef)
                or nameof(PostgresFunctions.pg_has_role)
                or nameof(PostgresFunctions.pg_current_snapshot)
                or nameof(PostgresFunctions.pg_current_xact_id)
                or nameof(PostgresFunctions.pg_current_xact_id_if_assigned)
                or nameof(PostgresFunctions.pg_snapshot_xmax)
                or nameof(PostgresFunctions.pg_snapshot_xmin)
                or nameof(PostgresFunctions.pg_visible_in_snapshot)
                or nameof(PostgresFunctions.pg_xact_commit_timestamp)
                or nameof(PostgresFunctions.pg_xact_status)
                or nameof(PostgresFunctions.array_to_tsvector)
                or nameof(PostgresFunctions.json_to_tsvector)
                or nameof(PostgresFunctions.jsonb_to_tsvector)
                or nameof(PostgresFunctions.get_current_ts_config)
                or nameof(PostgresFunctions.numnode)
                or nameof(PostgresFunctions.querytree)
                or nameof(PostgresFunctions.setweight)
                or nameof(PostgresFunctions.strip)
                or nameof(PostgresFunctions.ts_delete)
                or nameof(PostgresFunctions.ts_filter)
                or nameof(PostgresFunctions.ts_rewrite)
                or nameof(PostgresFunctions.tsquery_phrase)
                or nameof(PostgresFunctions.tsvector_to_array)
                or nameof(PostgresFunctions.ts_lexize)
                or nameof(PostgresFunctions.any_value)
                or nameof(PostgresFunctions.xmlagg)
                or nameof(PostgresFunctions.json_agg_strict)
                or nameof(PostgresFunctions.jsonb_agg_strict)
                or nameof(PostgresFunctions.json_object_agg_unique)
                or nameof(PostgresFunctions.json_object_agg_unique_strict)
                or nameof(PostgresFunctions.json_arrayagg)
                or nameof(PostgresFunctions.jsonb_arrayagg)
                or nameof(PostgresFunctions.json_objectagg)
                or nameof(PostgresFunctions.json_objectagg_unique)
                or nameof(PostgresFunctions.jsonb_objectagg)
                or nameof(PostgresFunctions.grouping);
        var postgresScalarBatch = directExtended || directMath || directKeyword || directTextSearch
            || directSetseed || directPostgresHelper || directVariadic || directCrypto
            || directCrcBigint || directPostgresVersionedScalar || directErrorOnNull || directTid;
        var commonAggregateBatch = directConcatWs || directAggregate || directCommonVariabilityAggregate
            || directCommonAverageSumAggregate || directCommonCountAggregate || directCommonMinMaxAggregate
            || directStringAgg || directArrayAgg || directDatePart || directFullText
            || directDateBuiltin || directConditional;
        var mysqlScalarBatch = directMySqlScalar;
        var sqliteScalarBatch = directSqliteScalar;
        var sqlServerScalarBatch = directSqlServerStringScalar || directSqlServerAggregate;
        var builtinBatch = crossProvider || directChoose || directClickHouseMultiIf || directPortableBinary;
        var clickHouseScalarBatch = visitor.Dialect.SupportsHigherOrderArrayFunctions
            && (directClickHouseDateConversion || directClickHouseBit || directClickHouseUrlIp
                || directClickHouseHash || directClickHouseNumeric || directClickHouseRounding
                || directClickHouseDateTime || directClickHouseEncoding || directClickHouseUuid
                || directClickHouseString || directClickHouseStringExtra || directClickHouseReinterpret
                || directClickHouseConversion || directClickHouseBitmapMap || directClickHouseArraySet
                || directClickHouseTuple || directClickHouseMap || directClickHouseHigherOrderArray
                || directClickHouseBranch || directClickHouseCatalogue || directClickHouseSequence
                || directClickHouseAggregate);
        if (requireBatchedScalarCatalog && !postgresScalarBatch && !commonAggregateBatch && !mysqlScalarBatch
            && !clickHouseScalarBatch && !sqliteScalarBatch && !sqlServerScalarBatch && !builtinBatch)
            return false;
        if (!directExtended && !directMath && !directKeyword && !directTextSearch && !directSetseed
            && !directPostgresHelper && !directVariadic && !directConcatWs && !directCrypto
            && !directCrcBigint && !directPostgresVersionedScalar && !directErrorOnNull && !directTid && !directAggregate
            && !directCommonVariabilityAggregate && !directCommonAverageSumAggregate && !directCommonCountAggregate
            && !directCommonMinMaxAggregate
            && !directStringAgg && !directArrayAgg && !directClickHouseAggregate
            && !directClickHouseSequence && !directClickHouseCatalogue
            && !directClickHouseMultiIf && !directClickHouseBranch && !directClickHouseDateConversion
            && !directClickHouseBit && !directClickHouseUrlIp && !directClickHouseHash
            && !directClickHouseNumeric && !directClickHouseRounding && !directClickHouseDateTime
            && !directClickHouseEncoding && !directClickHouseUuid && !directClickHouseString
            && !directClickHouseStringExtra && !directClickHouseReinterpret
            && !directClickHouseConversion && !directClickHouseBitmapMap && !directClickHouseArraySet
            && !directClickHouseTuple && !directClickHouseMap && !directClickHouseHigherOrderArray
            && !directDatePart && !directFullText
            && !directPortableBinary && !directDateBuiltin && !directConditional && !directChoose
            && !directSqlServerStringScalar && !directSqliteScalar && !directMySqlScalar
            && !directSqlServerAggregate && !crossProvider)
            return false;
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1)
            return false;
        if (directClickHouseDateTime && method.Name == nameof(ClickHouseFunctions.now64) && callOperands.Length == 2)
            ValidateDecodedClickHouseNow64Scale(operations, callOperands[1]);
        if (directClickHouseEncoding)
        {
            if (method.Name == nameof(ClickHouseFunctions.sqid_encode) && callOperands.Length == 2)
                ValidateDecodedClickHouseSqidEncode(operations, callOperands[1]);
            else if (method.Name == nameof(ClickHouseFunctions.bech32_encode) && callOperands.Length == 4)
                ValidateDecodedClickHouseBech32Encode(operations, callOperands[3]);
        }
        if (directClickHouseConversion)
            ValidateDecodedClickHouseConversion(operations, method, callOperands);
        if (directClickHouseTuple)
            ValidateDecodedClickHouseTupleMember(method, method.Name);
        if (directClickHouseMap && IsDecodedClickHouseMapMember(method.Name))
            ValidateDecodedClickHouseMapMember(operations, method, method.Name, callOperands);
        if (directPortableBinary && method.Name == nameof(CommonFunctions.crypt_gen_random))
            ValidateDecodedCryptGenRandom(operations, callOperands[1]);

        if (directExtended || directMath || directKeyword || directPostgresHelper || directVariadic)
            ExtendedScalarFunctionTranslator.RequireExtended(visitor);
        else if (directTextSearch)
            ExtendedScalarFunctionTranslator.RequireTextSearch(visitor);
        else if (directConcatWs)
        {
            if (visitor.Dialect.ScalarFunctions is not { } concatScalars || !concatScalars.Supports(method.Name))
                throw new NotSupportedException($"The {method.Name} function is not supported by this provider.");
        }
        else if (directCrypto)
        {
            if (!visitor.Dialect.SupportsCryptoFunctions)
                throw new NotSupportedException("The cryptographic hash functions (digest/sha256/sha224/sha384/sha512) require PostgreSQL.");
        }
        else if (directCrcBigint)
        {
            var sqlName = method.Name == nameof(PostgresFunctions.crc32_bigint) ? "crc32" : "crc32c";
            if (visitor.Dialect.ScalarFunctions?.Supports(sqlName) != true)
                throw new NotSupportedException($"The {sqlName} function requires an explicit PostgreSQL 18 or later dialect.");
        }
        else if (directPostgresVersionedScalar)
        {
            if (visitor.Dialect.ScalarFunctions?.Supports(method.Name) != true)
            {
                if (ExtendedScalarFunctionTranslator.TryGetRefusal(method, parameters.Length, out var versionedRefusal))
                    throw new NotSupportedException(versionedRefusal);
                return false;
            }
        }
        else if (directErrorOnNull)
        {
            if (visitor.Dialect is not SqlDialectBase { SupportsErrorOnNull: true })
                throw new NotSupportedException("error_on_null requires a PostgreSQL dialect configured for version 19 or later.");
        }
        else if (directTid)
        {
            if (visitor.Dialect is not SqlDialectBase { SupportsTidAccessors: true })
                throw new NotSupportedException("TID accessors require a PostgreSQL dialect configured for version 19 or later.");
        }
        else if (directStringAgg)
        {
            if (!visitor.Dialect.SupportsStringAgg)
                throw new NotSupportedException("The string_agg/array_agg aggregates are not supported by this provider.");
            if (parameters.Length == 3 && visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.None)
                throw new NotSupportedException("The FILTER clause is not supported by this provider.");
        }
        else if (directArrayAgg)
        {
            if (!visitor.Dialect.SupportsArrayAgg)
                throw new NotSupportedException("The string_agg/array_agg aggregates are not supported by this provider.");
            if (parameters.Length == 2 && visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.None)
                throw new NotSupportedException("The FILTER clause is not supported by this provider.");
        }
        else if (directAggregate)
        {
            var supported = method.Name switch
            {
                nameof(PostgresFunctions.bool_and) or nameof(PostgresFunctions.bool_or)
                    or nameof(PostgresFunctions.every) => visitor.Dialect.SupportsBooleanAggregates,
                nameof(PostgresFunctions.bit_and) or nameof(PostgresFunctions.bit_or)
                    or nameof(PostgresFunctions.bit_xor) => visitor.Dialect.SupportsBitAggregates,
                nameof(PostgresFunctions.range_agg) or nameof(PostgresFunctions.range_intersect_agg)
                    => visitor.Dialect.SupportsRanges,
                nameof(CommonFunctions.corr) or nameof(CommonFunctions.covar_pop)
                    or nameof(CommonFunctions.covar_samp) => visitor.Dialect.SupportsStatisticalAggregates,
                _ => visitor.Dialect.SupportsRegressionAggregates
            };
            if (!supported)
                throw new NotSupportedException(method.Name switch
                {
                    nameof(PostgresFunctions.bool_and) or nameof(PostgresFunctions.bool_or)
                        or nameof(PostgresFunctions.every) => "The bool_and/bool_or/every aggregates are not supported by this provider.",
                    nameof(PostgresFunctions.bit_and) or nameof(PostgresFunctions.bit_or)
                        or nameof(PostgresFunctions.bit_xor) => "The bit_and/bit_or/bit_xor aggregates are not supported by this provider.",
                    nameof(PostgresFunctions.range_agg) or nameof(PostgresFunctions.range_intersect_agg)
                        => "The range_agg/range_intersect_agg aggregates are not supported by this provider.",
                    nameof(CommonFunctions.corr) or nameof(CommonFunctions.covar_pop)
                        or nameof(CommonFunctions.covar_samp) => "The statistical (corr/covar) aggregates are not supported by this provider.",
                    _ => "The regr_* aggregates are not supported by this provider."
                });
        }
        else if (directClickHouseAggregate)
        {
            var refusal = method.Name switch
            {
                nameof(ClickHouseFunctions.uniq) or nameof(ClickHouseFunctions.uniq_exact)
                    or nameof(ClickHouseFunctions.uniq_combined) or nameof(ClickHouseFunctions.uniq_hll12)
                    when visitor.Dialect.UniqAggregates is null
                    => "The uniq/uniqExact/uniqCombined/uniqHLL12 aggregates are not supported by this provider.",
                nameof(ClickHouseFunctions.quantile) or nameof(ClickHouseFunctions.quantile_exact)
                    or nameof(ClickHouseFunctions.quantile_timing) or nameof(ClickHouseFunctions.median)
                    or nameof(ClickHouseFunctions.quantiles)
                    when visitor.Dialect.QuantileAggregates is null
                    => "The quantile/median aggregates are not supported by this provider.",
                nameof(ClickHouseFunctions.top_k) or nameof(ClickHouseFunctions.top_k_weighted)
                    when visitor.Dialect.TopKAggregates is null
                    => "The topK/topKWeighted aggregates are not supported by this provider.",
                nameof(ClickHouseFunctions.group_array) or nameof(ClickHouseFunctions.group_uniq_array)
                    when !visitor.Dialect.SupportsArrayFunctions
                    => "The groupArray/groupUniqArray aggregates are not supported by this provider.",
                nameof(ClickHouseFunctions.arg_min) or nameof(ClickHouseFunctions.arg_max)
                    when !visitor.Dialect.SupportsArgMinMax
                    => "The argMin/argMax aggregates are not supported by this provider.",
                nameof(ClickHouseFunctions.any_last) when !visitor.Dialect.SupportsAnyLastAggregate
                    => "The anyLast aggregates are not supported by this provider.",
                nameof(CommonFunctions.any_agg) when !visitor.Dialect.SupportsAnyValueAggregate
                    => "The ANY_VALUE/any aggregates are not supported by this provider.",
                _ => null,
            };
            if (refusal is not null)
                throw new NotSupportedException(refusal);
        }
        else if (directClickHouseSequence)
        {
            if (visitor.Dialect.SequenceAggregates is null)
                throw new NotSupportedException("The windowFunnel/retention/sequenceMatch aggregates are not supported by this provider.");
        }
        else if (directClickHouseCatalogue)
        {
            if (visitor.Dialect.ClickHouseAggregates is not { } clickHouseAggregates
                || !clickHouseAggregates.Supports(method.Name))
                throw new NotSupportedException($"The {method.Name} aggregate is not supported by this provider.");
        }
        else if (directClickHouseMultiIf)
        {
            if (visitor.Dialect.MultiIf is null)
                throw new NotSupportedException("The multiIf conditional function is not supported by this provider.");
        }
        else if (directClickHouseBranch)
        {
            throw new NotSupportedException("The when/otherwise branches can only be used inside multi_if.");
        }
        else if (directClickHouseDateConversion)
        {
            if (visitor.Dialect.DateConversion is null)
                throw new NotSupportedException(
                    "The date conversion functions (toDate/toDateTime/toDate32/toStartOf*/toMonday/toYYYYMM/toUnixTimestamp) are not supported by this provider.");
        }
        else if (directClickHouseBit)
        {
            if (visitor.Dialect.ScalarFunctions is not { } bitScalars || !bitScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseUrlIp)
        {
            if (visitor.Dialect.ScalarFunctions is not { } urlIpScalars || !urlIpScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseHash)
        {
            if (visitor.Dialect.ScalarFunctions is not { } hashScalars || !hashScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseNumeric)
        {
            if (visitor.Dialect.ScalarFunctions is not { } numericScalars || !numericScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseRounding)
        {
            if (visitor.Dialect.ScalarFunctions is not { } roundingScalars || !roundingScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseDateTime)
        {
            if (visitor.Dialect.ScalarFunctions is not { } dateTimeScalars || !dateTimeScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseEncoding)
        {
            if (visitor.Dialect.ScalarFunctions is not { } encodingScalars || !encodingScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseUuid)
        {
            if (visitor.Dialect.ScalarFunctions is not { } uuidScalars || !uuidScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseString)
        {
            if (visitor.Dialect.ScalarFunctions is not { } stringScalars || !stringScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseStringExtra)
        {
            if (visitor.Dialect.ScalarFunctions is not { } extraScalars || !extraScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseReinterpret)
        {
            if (visitor.Dialect.ScalarFunctions is not { } reinterpretScalars || !reinterpretScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseConversion)
        {
            if (visitor.Dialect.ScalarFunctions is not { } conversionScalars || !conversionScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseBitmapMap)
        {
            if (visitor.Dialect.ScalarFunctions is not { } bitmapScalars || !bitmapScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseArraySet)
        {
            if (visitor.Dialect.ScalarFunctions is not { } arraySetScalars || !arraySetScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseTuple)
        {
            if (visitor.Dialect.ScalarFunctions is not { } tupleScalars || !tupleScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseMap)
        {
            if (visitor.Dialect.ScalarFunctions is not { } mapScalars || !mapScalars.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.ScalarFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directClickHouseHigherOrderArray)
        {
            if (method.Name == nameof(ClickHouseFunctions.array_fold))
                ArraySqlTranslator.RequireArrayFunctions(visitor);
            else
                ArraySqlTranslator.RequireHigherOrderArrayFunctions(visitor);
        }
        else if (directDateBuiltin)
        {
            if (method.Name == nameof(CommonFunctions.date_trunc))
            {
                if (!visitor.Dialect.SupportsDateTrunc)
                    throw new NotSupportedException("The date_trunc function is not supported by this provider.");
            }
            else if (!visitor.Dialect.SupportsDateArithmetic)
                throw new NotSupportedException("The date arithmetic functions are not supported by this provider.");
        }
        else if (directDatePart || directFullText)
        {
            if (directFullText && !visitor.Dialect.SupportsFullText)
                throw new NotSupportedException("The full-text predicates (contains/freetext) are not supported by this provider.");
        }
        else if (directConditional)
        {
            if (method.Name == nameof(CommonFunctions.iif))
            {
                if (visitor.Dialect.Iif is null)
                    throw new NotSupportedException("The iif conditional function is not supported by this provider.");
            }
            else if ((method.Name is nameof(CommonFunctions.greatest) or nameof(CommonFunctions.least))
                && !visitor.Dialect.SupportsGreatestLeast)
                throw new NotSupportedException("The greatest/least functions are not supported by this provider.");
        }
        else if (directChoose)
        {
            if (!visitor.Dialect.SupportsChoose)
                throw new NotSupportedException("The choose conditional function is not supported by this provider.");
        }
        else if (directSqlServerStringScalar)
        {
            if (visitor.Dialect.SqlServerFunctions is not { } sqlServerFunctions
                || !sqlServerFunctions.Supports(method.Name))
                throw new NotSupportedException(
                    visitor.Dialect.SqlServerFunctions?.GetUnsupportedReason(method.Name)
                    ?? $"The {method.Name} function is not supported by this provider.");
        }
        else if (directSqliteScalar)
        {
            if (method.Name == nameof(SqliteFunctions.median))
                throw new NotSupportedException("The median function is not supported by SQLite.");
            if (method.Name == nameof(SqliteFunctions.percentile))
                throw new NotSupportedException("The percentile function is not supported by SQLite.");
            if (visitor.Dialect.SqliteFunctions is not { } sqliteFunctions
                || !sqliteFunctions.Supports(method.Name))
                throw new NotSupportedException(
                    $"The SQLite function '{method.Name}' is not supported by this provider.");
        }
        else if (directMySqlScalar)
        {
            if (method.Name == nameof(MySqlFunctions.percentile))
                throw new NotSupportedException(
                    $"The percentile function is not supported by {AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect)}.");
            if (method.Name == nameof(MySqlFunctions.median))
            {
                if (!visitor.Dialect.SupportsPercentileWindow)
                    throw new NotSupportedException(
                        $"The median function is not supported by {AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect)}.");
                throw new NotSupportedException(
                    "The window function percentile_cont must be completed with Over(...).");
            }
            if (visitor.Dialect.MySqlFunctions is not { } mySqlFunctions
                || !mySqlFunctions.Supports(method.Name))
                throw new NotSupportedException(
                    $"The {method.Name} function is not supported by this provider.");
        }
        else if (directSqlServerAggregate)
        {
            var supported = method.Name switch
            {
                nameof(SqlServerFunctions.product) => visitor.Dialect.SupportsProductAggregate,
                nameof(SqlServerFunctions.approx_count_distinct) => visitor.Dialect.SupportsApproxCountDistinctAggregate,
                nameof(SqlServerFunctions.checksum_agg) => visitor.Dialect.SupportsChecksumAggregate,
                nameof(SqlServerFunctions.grouping_id) => visitor.Dialect.SupportsGroupingIdAggregate,
                nameof(SqlServerFunctions.approx_percentile_cont) => visitor.Dialect.SupportsApproxPercentileCont,
                _ => visitor.Dialect.SupportsApproxPercentileDisc
            };
            if (!supported)
                throw new NotSupportedException(method.Name switch
                {
                    nameof(SqlServerFunctions.product)
                        => visitor.Dialect.SqlServerFunctions?.GetUnsupportedReason("product")
                            ?? "The product aggregates are not supported by this provider.",
                    nameof(SqlServerFunctions.approx_count_distinct)
                        => visitor.Dialect.SqlServerFunctions?.GetUnsupportedReason("approx_count_distinct")
                            ?? "The approx_count_distinct aggregates are not supported by this provider.",
                    nameof(SqlServerFunctions.checksum_agg)
                        => visitor.Dialect.SqlServerFunctions?.GetUnsupportedReason("checksum_agg")
                            ?? "The checksum_agg aggregates are not supported by this provider.",
                    nameof(SqlServerFunctions.grouping_id)
                        => visitor.Dialect.SqlServerFunctions?.GetUnsupportedReason("grouping_id")
                            ?? "The grouping_id function is not supported by this provider.",
                    _ => visitor.Dialect.SqlServerFunctions?.GetUnsupportedReason(method.Name)
                        ?? $"The {method.Name} function is not supported by this provider."
                });
        }
        else if (directSetseed)
        {
            if (!visitor.Dialect.SupportsRandomSeed)
                throw new NotSupportedException("The random seed function (setseed) requires PostgreSQL.");
        }
        else if (directPortableBinary)
        {
            var supported = method.Name switch
            {
                nameof(CommonFunctions.base64_encode) => visitor.Dialect.SupportsBase64Encode,
                nameof(CommonFunctions.base64_decode) => visitor.Dialect.SupportsBase64Decode,
                _ => visitor.Dialect.SupportsCryptGenRandom
            };
            if (!supported)
                throw new NotSupportedException($"The {method.Name} function is not supported by this provider.");
        }
        else if (directCommonVariabilityAggregate || directCommonAverageSumAggregate || directCommonCountAggregate
            || directCommonMinMaxAggregate)
        {
            // Aggregates map through MakeAggregate/MakeCount on every provider; no extra capability check applies.
        }
        else
        {
            if (visitor.Dialect.ScalarFunctions is not { } scalars || !scalars.Supports(method.Name))
                throw new NotSupportedException($"The {method.Name} function is not supported by this provider.");
        }

        if (method.Name == nameof(PostgresFunctions.any_value)
            && !TypeFacts.IsSingleColumnProjection(method.ReturnType))
            throw new NotSupportedException(
                "The any_value aggregate is polymorphic (anyelement): its result type is the argument's own type, " +
                $"and '{method.ReturnType.Name}' is not a single-column CLR shape this provider can read back. Use a column " +
                "whose CLR type is a primitive, string, date/time, decimal, Guid or byte array, or project the value " +
                "with an explicit conversion.");

        if (validateOnly)
        {
            if (postgresScalarBatch)
            {
                if (directMath && method.Name == nameof(PostgresFunctions.random) && parameters.Length == 2
                    && visitor.Dialect is not SqlDialectBase { SupportsTemporalRandom: true })
                    throw new NotSupportedException(
                        "Temporal random(min, max) requires a PostgreSQL dialect configured for version 19 or later.");
                if (directVariadic)
                {
                    var arrayOperation = operations[callOperands[parameters.Length]];
                    if (arrayOperation.NodeType != ExpressionType.NewArrayInit || arrayOperation.ArrayElements is null)
                        return false;
                }
                return true;
            }
            if (directConcatWs)
            {
                var arrayOperation = operations[callOperands[parameters.Length]];
                return arrayOperation.NodeType == ExpressionType.NewArrayInit && arrayOperation.ArrayElements is not null;
            }
            if (directAggregate)
                return true;
            if (directCommonVariabilityAggregate)
                return parameters.Length == 1;
            if (directCommonAverageSumAggregate)
            {
                if (parameters.Length is not (1 or 2) || callOperands.Length != parameters.Length + 1)
                    return false;
                if (parameters.Length == 2)
                {
                    if (visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.None)
                        throw new NotSupportedException("The FILTER clause is not supported by this provider.");
                    if (!TryValidateDecodedFilterPredicate(visitor, analysis, operations, callOperands[2]))
                        return false;
                }
                return true;
            }
            if (directCommonCountAggregate)
            {
                if (parameters.Length != 1)
                    return false;
                if (parameters[0].ParameterType == typeof(Expression<Func<bool>>))
                {
                    if (callOperands.Length != 2)
                        return false;
                    if (visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.None)
                        throw new NotSupportedException("The FILTER clause is not supported by this provider.");
                    return TryValidateDecodedFilterPredicate(visitor, analysis, operations, callOperands[1]);
                }
                var arrayOperation = operations[callOperands[1]];
                return arrayOperation.NodeType == ExpressionType.NewArrayInit && arrayOperation.ArrayElements is not null;
            }
            if (directCommonMinMaxAggregate)
            {
                if (parameters.Length is not (1 or 2) || callOperands.Length != parameters.Length + 1)
                    return false;
                if (parameters.Length == 2)
                {
                    if (visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.None)
                        throw new NotSupportedException("The FILTER clause is not supported by this provider.");
                    if (!TryValidateDecodedFilterPredicate(visitor, analysis, operations, callOperands[2]))
                        return false;
                }
                return true;
            }
            if (directStringAgg)
            {
                if (parameters.Length is not (2 or 3) || callOperands.Length != parameters.Length + 1)
                    return false;
                if (parameters.Length == 3
                    && !TryValidateDecodedFilterPredicate(visitor, analysis, operations, callOperands[3]))
                    return false;
                if (ReferenceEquals(SqlStringLiteralPolicies.For(visitor.Dialect), SqlStringLiteralPolicy.MySql))
                {
                    var delimiterOperation = operations[callOperands[2]];
                    var constantSeparator = delimiterOperation.NodeType == ExpressionType.Constant
                        && delimiterOperation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: string or char }
                        ? delimiterOperation.Operand.LiteralValue switch
                        {
                            string value => value,
                            char value => value.ToString(),
                            _ => null,
                        }
                        : null;
                    if (constantSeparator is null)
                        throw new NotSupportedException(
                            "The GROUP_CONCAT separator on MySQL/MariaDB requires a non-null constant string literal: " +
                            "the SEPARATOR grammar accepts a text token, not a parameter or an expression.");
                }
                return true;
            }
            if (directArrayAgg)
            {
                if (parameters.Length is not (1 or 2) || callOperands.Length != parameters.Length + 1)
                    return false;
                return parameters.Length != 2
                    || TryValidateDecodedFilterPredicate(visitor, analysis, operations, callOperands[2]);
            }
            if (directDatePart)
                return TryRenderDecodedDatePartBuiltin(visitor, analysis, operations, method, callOperands,
                    out sql, validateOnly: true);
            if (directFullText)
                return TryRenderDecodedFullTextBuiltin(visitor, analysis, operations, method, callOperands,
                    out sql, validateOnly: true);
            if (directDateBuiltin)
                return TryRenderDecodedDateBuiltin(visitor, analysis, operations, method, callOperands,
                    out sql, validateOnly: true);
            if (directConditional)
                return TryRenderDecodedConditionalBuiltin(visitor, analysis, operations, method, callOperands,
                    out sql, validateOnly: true);
            if (mysqlScalarBatch)
                return true;
            if (clickHouseScalarBatch)
            {
                if (directClickHouseHigherOrderArray)
                    return TryRenderDecodedClickHouseHigherOrderArray(visitor, analysis, operations, method,
                        callOperands, out sql, validateOnly: true);
                return true;
            }
            if (sqliteScalarBatch)
                return TryRenderDecodedSqliteNativeScalar(visitor, analysis, operations, method, callOperands,
                    out sql, validateOnly: true);
            if (sqlServerScalarBatch)
            {
                if (method.Name is nameof(SqlServerFunctions.left_shift) or nameof(SqlServerFunctions.right_shift)
                    or nameof(SqlServerFunctions.bit_count) or nameof(SqlServerFunctions.get_bit)
                    or nameof(SqlServerFunctions.set_bit))
                {
                    if (callOperands.Length < 2
                        || operations[callOperands[1]].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
                        return false;
                    var bitOperandType = Nullable.GetUnderlyingType(method.GetParameters()[0].ParameterType)
                        ?? method.GetParameters()[0].ParameterType;
                    if (bitOperandType != typeof(byte) && bitOperandType != typeof(short)
                        && bitOperandType != typeof(int) && bitOperandType != typeof(long))
                        throw new NotSupportedException(
                            $"The bit-manipulation operand type '{bitOperandType.Name}' has no SQL Server equivalent.");
                }
                return true;
            }
            if (builtinBatch)
            {
                if (directClickHouseMultiIf)
                    return TryRenderDecodedMultiIf(visitor, analysis, operations, method, callOperands,
                        out sql, validateOnly: true);
                return true;
            }
            return false;
        }

        if (directSqlServerAggregate)
        {
            if (method.Name == nameof(SqlServerFunctions.grouping_id))
            {
                if (parameters.Length != 1 || callOperands.Length != 2)
                    return false;
                var groupingOperation = operations[callOperands[1]];
                if (groupingOperation.NodeType != ExpressionType.NewArrayInit
                    || groupingOperation.ArrayElements is not { } groupingElements)
                {
                    if (groupingOperation.ResultType == typeof(object?[]) || groupingOperation.ResultType == typeof(object[]))
                        throw new NotSupportedException("The grouping_id arguments must be inline expressions, not a captured array.");
                    return false;
                }
                if (groupingElements.Length == 0)
                    throw new NotSupportedException("The grouping_id function requires at least one argument.");
                var groupingArguments = new string[groupingElements.Length];
                for (var i = 0; i < groupingElements.Length; i++)
                    if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, groupingElements[i], out groupingArguments[i]))
                        return false;
                sql = $"{visitor.Dialect.MakeAggregate("grouping_id")}({string.Join(", ", groupingArguments)})";
                return true;
            }

            var serverArguments = new string[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
                if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[i + 1], out serverArguments[i]))
                    return false;

            if (method.Name is nameof(SqlServerFunctions.approx_percentile_cont)
                or nameof(SqlServerFunctions.approx_percentile_disc))
            {
                if (parameters.Length != 2 || callOperands.Length != 3)
                    return false;
                var provider = AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect);
                var fractionScalar = operations[callOperands[1]];
                while (fractionScalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                    && fractionScalar.OperatorMethod is null
                    && fractionScalar.ChildIndex is int fractionChild
                    && (uint)fractionChild < (uint)operations.Length)
                    fractionScalar = operations[fractionChild];
                if ((ReferencesQueryOperand(operations, callOperands[1])
                        && fractionScalar.Operand.Kind != IrOperandKind.PositionalParameter)
                    || !TryReadDecodedFraction(visitor, analysis, operations, callOperands[1], out var fraction))
                    throw new NotSupportedException(
                        $"The fraction for {method.Name} on {provider} must be a constant or a captured scalar.");
                AdvancedAggregateTranslator.ValidateFraction(fraction, method.Name, provider);
                var orderKey = operations[callOperands[2]];
                while (orderKey.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                    && orderKey.OperatorMethod is null
                    && orderKey.ChildIndex is int orderChild
                    && (uint)orderChild < (uint)operations.Length)
                    orderKey = operations[orderChild];
                if (orderKey.Operand is { Kind: IrOperandKind.Literal })
                    throw new NotSupportedException(
                        $"The order expression for {method.Name} on {provider} must be a column, " +
                        "a parameter or a computed expression, not NULL or a literal constant.");
                var aggregateSql = $"{method.Name}({serverArguments[0]})";
                sql = visitor.Dialect.MakeWithinGroup(aggregateSql, serverArguments[1], visitor.KeywordCase);
                return true;
            }

            if ((method.Name is nameof(SqlServerFunctions.approx_count_distinct) or nameof(SqlServerFunctions.checksum_agg))
                && serverArguments[0] == "null")
            {
                var argumentType = operations[callOperands[1]].ResultType;
                var operandType = Nullable.GetUnderlyingType(argumentType) ?? argumentType;
                if (operandType != typeof(byte) && operandType != typeof(short) && operandType != typeof(int)
                    && operandType != typeof(long) && operandType != typeof(float) && operandType != typeof(double)
                    && operandType != typeof(decimal) && operandType != typeof(DateTimeOffset))
                    throw new NotSupportedException(
                        $"The {operandType.Name} operand type has no typed NULL on {AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect)}.");
                serverArguments[0] = $"CAST(NULL AS {visitor.Dialect.MakeTypeName(operandType)})";
            }
            var callSql = $"{visitor.Dialect.MakeAggregate(method.Name)}({serverArguments[0]})";
            sql = visitor.Dialect.MakeArrayResult(method.Name, callSql, method.ReturnType);
            return true;
        }
        if (directClickHouseAggregate)
        {
            if (method.Name == nameof(ClickHouseFunctions.quantiles))
            {
                if (parameters.Length != 2 || callOperands.Length != 3)
                    return false;
                var levelsOperation = operations[callOperands[1]];
                if (levelsOperation.NodeType != ExpressionType.NewArrayInit || levelsOperation.ArrayElements is not { } levelElements)
                    throw new NotSupportedException("The quantiles levels must be inline expressions, not a captured array.");
                var levelParts = new string[levelElements.Length];
                for (var i = 0; i < levelElements.Length; i++)
                    if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, levelElements[i], out levelParts[i]))
                        return false;
                if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[2], out var quantileValue))
                    return false;
                sql = visitor.Dialect.QuantileAggregates!.RenderLevels("quantiles", string.Join(", ", levelParts), quantileValue);
                return true;
            }
            var clickHouseArguments = new string[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
                if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[i + 1], out clickHouseArguments[i]))
                    return false;
            sql = method.Name switch
            {
                nameof(ClickHouseFunctions.uniq) or nameof(ClickHouseFunctions.uniq_exact)
                    or nameof(ClickHouseFunctions.uniq_combined) or nameof(ClickHouseFunctions.uniq_hll12)
                    => visitor.Dialect.UniqAggregates!.Render(method.Name, clickHouseArguments[0]),
                nameof(ClickHouseFunctions.quantile) or nameof(ClickHouseFunctions.quantile_exact)
                    or nameof(ClickHouseFunctions.quantile_timing)
                    => visitor.Dialect.QuantileAggregates!.Render(method.Name, clickHouseArguments[0], clickHouseArguments[1]),
                nameof(ClickHouseFunctions.median)
                    => visitor.Dialect.QuantileAggregates!.RenderMedian(clickHouseArguments[0]),
                nameof(ClickHouseFunctions.top_k)
                    => visitor.Dialect.MakeArrayResult(method.Name,
                        visitor.Dialect.TopKAggregates!.Render(method.Name, clickHouseArguments[0], clickHouseArguments[1]),
                        method.ReturnType),
                nameof(ClickHouseFunctions.top_k_weighted)
                    => visitor.Dialect.MakeArrayResult(method.Name,
                        visitor.Dialect.TopKAggregates!.RenderWeighted(method.Name, clickHouseArguments[0], clickHouseArguments[1], clickHouseArguments[2]),
                        method.ReturnType),
                nameof(ClickHouseFunctions.group_array) or nameof(ClickHouseFunctions.group_uniq_array)
                    or nameof(ClickHouseFunctions.any_last) or nameof(CommonFunctions.any_agg)
                    => visitor.Dialect.MakeArrayResult(method.Name,
                        $"{visitor.Dialect.MakeAggregate(method.Name)}({clickHouseArguments[0]})",
                        method.ReturnType),
                _ => $"{visitor.Dialect.MakeAggregate(method.Name)}({string.Join(", ", clickHouseArguments)})"
            };
            return true;
        }
        if (directPortableBinary)
        {
            if (!TryRenderDecodedPortableBinary(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directDatePart)
        {
            if (!TryRenderDecodedDatePartBuiltin(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directFullText)
        {
            if (!TryRenderDecodedFullTextBuiltin(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directDateBuiltin)
        {
            if (!TryRenderDecodedDateBuiltin(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directConditional)
        {
            if (!TryRenderDecodedConditionalBuiltin(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directSqlServerStringScalar)
        {
            if (!TryRenderDecodedSqlServerScalar(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directSqliteScalar)
        {
            if (!TryRenderDecodedSqliteNativeScalar(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directMySqlScalar)
        {
            if (!TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directChoose)
        {
            if (!TryRenderDecodedChoose(visitor, analysis, operations, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseMultiIf)
        {
            if (!TryRenderDecodedMultiIf(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseDateConversion)
        {
            if (!TryRenderDecodedClickHouseDateConversion(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseBit)
        {
            if (!TryRenderDecodedClickHouseBit(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseUrlIp)
        {
            if (!TryRenderDecodedClickHouseUrlIp(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseHash)
        {
            if (!TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseNumeric)
        {
            if (!TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseRounding)
        {
            if (!TryRenderDecodedClickHouseRounding(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseDateTime)
        {
            if (!TryRenderDecodedClickHouseDateTime(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseEncoding)
        {
            if (!TryRenderDecodedClickHouseEncoding(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseUuid)
        {
            if (!TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseString)
        {
            if (!TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseStringExtra)
        {
            if (!TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseReinterpret)
        {
            if (!TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseConversion)
        {
            if (!TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseBitmapMap)
        {
            if (!TryRenderDecodedClickHouseBitmapMap(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseArraySet)
        {
            if (!TryRenderDecodedClickHouseArraySet(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseTuple)
        {
            if (!TryRenderDecodedClickHouseTuple(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseMap)
        {
            if (!TryRenderDecodedClickHouseMap(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseHigherOrderArray)
        {
            if (!TryRenderDecodedClickHouseHigherOrderArray(visitor, analysis, operations, method, callOperands, out sql))
                return false;
            return true;
        }
        if (directClickHouseSequence)
        {
            var sequenceAggregates = visitor.Dialect.SequenceAggregates
                ?? throw new NotSupportedException("The windowFunnel/retention/sequenceMatch aggregates are not supported by this provider.");
            var isRetention = method.Name == nameof(ClickHouseFunctions.retention);
            var conditionsIndex = callOperands[isRetention ? 1 : 3];
            var conditionsOperation = operations[conditionsIndex];
            if (conditionsOperation.NodeType != ExpressionType.NewArrayInit
                || conditionsOperation.ArrayElements is not { } conditionElements)
                throw new NotSupportedException(
                    "The windowFunnel/retention/sequenceMatch conditions must be inline expressions, not a captured array.");
            string? renderedParameters = null;
            var sequenceArguments = new List<string>(conditionElements.Length + (isRetention ? 0 : 1));
            if (!isRetention)
            {
                if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[1], out var parameter))
                    return false;
                renderedParameters = parameter;
                if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[2], out var timestamp))
                    return false;
                sequenceArguments.Add(timestamp);
            }
            for (var i = 0; i < conditionElements.Length; i++)
            {
                if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, conditionElements[i], out var condition))
                    return false;
                sequenceArguments.Add(condition);
            }
            var sequenceCall = sequenceAggregates.Render(method.Name, renderedParameters, string.Join(", ", sequenceArguments));
            sql = visitor.Dialect.MakeArrayResult(method.Name, sequenceCall, method.ReturnType);
            return true;
        }
        if (directClickHouseCatalogue)
        {
            if (visitor.Dialect.ClickHouseAggregates is not { } clickHouseAggregates
                || !clickHouseAggregates.Supports(method.Name))
                throw new NotSupportedException($"The {method.Name} aggregate is not supported by this provider.");
            if (method.Name is nameof(ClickHouseFunctions.sequence_count)
                or nameof(ClickHouseFunctions.sequence_match_events))
            {
                if (parameters.Length != 3 || callOperands.Length != 4)
                    throw new NotSupportedException($"The {method.Name} conditions must be inline expressions, not a captured array.");
                var conditionsOperation = operations[callOperands[3]];
                if (conditionsOperation.NodeType != ExpressionType.NewArrayInit
                    || conditionsOperation.ArrayElements is not { } conditionElements)
                    throw new NotSupportedException($"The {method.Name} conditions must be inline expressions, not a captured array.");
                if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[1], out var pattern)
                    || !TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[2], out var timestamp))
                    return false;
                var sequenceArguments = new List<string>(conditionElements.Length + 1) { timestamp };
                for (var i = 0; i < conditionElements.Length; i++)
                {
                    if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, conditionElements[i], out var condition))
                        return false;
                    sequenceArguments.Add(condition);
                }
                sql = clickHouseAggregates.RenderParameterised(method.Name, [pattern], sequenceArguments, method.ReturnType);
                return true;
            }
            if (method.Name == nameof(ClickHouseFunctions.sequence_next_node))
            {
                if (parameters.Length != 6 || callOperands.Length != 7
                    || operations[callOperands[6]] is not { NodeType: ExpressionType.NewArrayInit, ArrayElements: { } eventElements })
                    throw new NotSupportedException(
                        "The sequence_next_node events must be inline expressions, not a captured array.");
                if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[1], out var direction)
                    || !TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[2], out var basePosition)
                    || !TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[3], out var timestamp)
                    || !TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[4], out var eventColumn)
                    || !TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[5], out var baseCondition))
                    return false;
                var nextNodeArguments = new List<string>(eventElements.Length + 3)
                {
                    timestamp, eventColumn, baseCondition
                };
                for (var i = 0; i < eventElements.Length; i++)
                {
                    if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, eventElements[i], out var condition))
                        return false;
                    nextNodeArguments.Add(condition);
                }
                sql = clickHouseAggregates.RenderParameterised(method.Name, [direction, basePosition], nextNodeArguments, method.ReturnType);
                return true;
            }
            if (method.Name == nameof(ClickHouseFunctions.group_format))
            {
                if (parameters.Length != 2 || callOperands.Length != 3
                    || operations[callOperands[2]] is not { NodeType: ExpressionType.NewArrayInit, ArrayElements: { } valueElements })
                    throw new NotSupportedException("The group_format values must be inline expressions, not a captured array.");
                if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[1], out var format))
                    return false;
                var groupFormatArguments = new List<string>(valueElements.Length);
                for (var i = 0; i < valueElements.Length; i++)
                {
                    if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, valueElements[i], out var value))
                        return false;
                    groupFormatArguments.Add(value);
                }
                sql = clickHouseAggregates.RenderParameterised(method.Name, [format], groupFormatArguments, method.ReturnType);
                return true;
            }
            if (method.Name is nameof(ClickHouseFunctions.max_map) or nameof(ClickHouseFunctions.min_map)
                or nameof(ClickHouseFunctions.group_array_intersect))
            {
                var expectedArrays = method.Name == nameof(ClickHouseFunctions.group_array_intersect) ? 1 : 2;
                if (parameters.Length != expectedArrays || callOperands.Length != expectedArrays + 1)
                    return false;
                var arrayArguments = new string[expectedArrays];
                for (var i = 0; i < expectedArrays; i++)
                    if (!TryRenderDecodedClickHouseArrayArgument(visitor, analysis, operations, callOperands[i + 1], out arrayArguments[i]))
                        return false;
                sql = clickHouseAggregates.Render(method.Name, arrayArguments, method.ReturnType);
                return true;
            }
            var pluralShape = method.Name switch
            {
                nameof(ClickHouseFunctions.quantiles_exact) or nameof(ClickHouseFunctions.quantiles_exact_low)
                    or nameof(ClickHouseFunctions.quantiles_exact_high)
                    or nameof(ClickHouseFunctions.quantiles_timing) or nameof(ClickHouseFunctions.quantiles_tdigest)
                    or nameof(ClickHouseFunctions.quantiles_bfloat16)
                    => (Leading: 0, Trailing: 1),
                nameof(ClickHouseFunctions.quantiles_exact_weighted)
                    or nameof(ClickHouseFunctions.quantiles_prometheus_histogram)
                    => (Leading: 0, Trailing: 2),
                nameof(ClickHouseFunctions.quantiles_dd) or nameof(ClickHouseFunctions.quantiles_gk)
                    => (Leading: 1, Trailing: 1),
                _ => (Leading: -1, Trailing: 0),
            };
            if (pluralShape.Leading >= 0)
            {
                if (parameters.Length != pluralShape.Leading + 1 + pluralShape.Trailing)
                    throw new NotSupportedException($"The {method.Name} aggregate has an unexpected argument count.");
                var levelsOperand = operations[callOperands[pluralShape.Leading + 1]];
                if (levelsOperand.NodeType != ExpressionType.NewArrayInit || levelsOperand.ArrayElements is not { } levelElements)
                    throw new NotSupportedException("The quantiles levels must be inline expressions, not a captured array.");
                var pluralParameters = new List<string>(pluralShape.Leading + levelElements.Length);
                for (var i = 0; i < pluralShape.Leading; i++)
                {
                    if (!TryRenderDecodedCatalogueParameter(visitor, analysis, operations, callOperands[i + 1], out var leadingParameter))
                        return false;
                    pluralParameters.Add(leadingParameter);
                }
                for (var i = 0; i < levelElements.Length; i++)
                {
                    if (!TryRenderDecodedCatalogueParameter(visitor, analysis, operations, levelElements[i], out var levelParameter))
                        return false;
                    pluralParameters.Add(levelParameter);
                }
                var pluralArguments = new string[pluralShape.Trailing];
                for (var i = 0; i < pluralShape.Trailing; i++)
                    if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations,
                            callOperands[pluralShape.Leading + 2 + i], out pluralArguments[i]))
                        return false;
                sql = clickHouseAggregates.RenderParameterised(method.Name, pluralParameters, pluralArguments, method.ReturnType);
                return true;
            }
            var parameterCount = method.Name switch
            {
                nameof(ClickHouseFunctions.quantile_tdigest) or nameof(ClickHouseFunctions.quantile_bfloat16)
                    or nameof(ClickHouseFunctions.quantile_prometheus_histogram)
                    or nameof(ClickHouseFunctions.approx_top_k) or nameof(ClickHouseFunctions.approx_top_sum)
                    or nameof(ClickHouseFunctions.uniq_up_to) or nameof(ClickHouseFunctions.histogram)
                    or nameof(ClickHouseFunctions.group_array_sorted) or nameof(ClickHouseFunctions.group_array_last)
                    => 1,
                nameof(ClickHouseFunctions.quantile_gk) or nameof(ClickHouseFunctions.quantile_dd) => 2,
                nameof(ClickHouseFunctions.mean_z_test) => 3,
                nameof(ClickHouseFunctions.group_concat) or nameof(ClickHouseFunctions.group_array_sample)
                    => parameters.Length - 1,
                nameof(ClickHouseFunctions.group_array_insert_at) => parameters.Length == 4 ? 2 : 0,
                nameof(ClickHouseFunctions.sparkbar) => parameters.Length == 5 ? 3 : 1,
                nameof(ClickHouseFunctions.time_series_instant_rate_to_grid)
                    or nameof(ClickHouseFunctions.time_series_rate_to_grid)
                    or nameof(ClickHouseFunctions.time_series_resample_to_grid_with_staleness) => 4,
                _ => 0
            };
            if (parameterCount > parameters.Length)
                return false;
            var catalogueParameters = parameterCount == 0 ? null : new string[parameterCount];
            var catalogueArguments = new string[parameters.Length - parameterCount];
            for (var i = 0; i < parameters.Length; i++)
            {
                if (i < parameterCount)
                {
                    if (!TryRenderDecodedCatalogueParameter(visitor, analysis, operations, callOperands[i + 1], out var catalogueParameter))
                        return false;
                    catalogueParameters![i] = catalogueParameter;
                }
                else if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[i + 1], out catalogueArguments[i - parameterCount]))
                    return false;
            }
            sql = catalogueParameters is null
                ? clickHouseAggregates.Render(method.Name, catalogueArguments, method.ReturnType)
                : clickHouseAggregates.RenderParameterised(method.Name, catalogueParameters, catalogueArguments, method.ReturnType);
            return true;
        }
        if (directStringAgg)
        {
            if (parameters.Length is not (2 or 3) || callOperands.Length != parameters.Length + 1)
                return false;
            if (parameters.Length == 3
                && !TryValidateDecodedFilterPredicate(visitor, analysis, operations, callOperands[3]))
                return false;
            string stringValue;
            if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[1], out stringValue)
                && !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[1], out stringValue))
                return false;
            string delimiter;
            if (ReferenceEquals(SqlStringLiteralPolicies.For(visitor.Dialect), SqlStringLiteralPolicy.MySql))
            {
                var delimiterOperation = operations[callOperands[2]];
                var constantSeparator = delimiterOperation.NodeType == ExpressionType.Constant
                    && delimiterOperation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: string or char }
                    ? delimiterOperation.Operand.LiteralValue switch
                    {
                        string value => value,
                        char value => value.ToString(),
                        _ => null,
                    }
                    : null;
                if (constantSeparator is null)
                    throw new NotSupportedException(
                        "The GROUP_CONCAT separator on MySQL/MariaDB requires a non-null constant string literal: " +
                        "the SEPARATOR grammar accepts a text token, not a parameter or an expression.");
                delimiter = SqlStringLiteralPolicies.For(visitor.Dialect)
                    .Render(constantSeparator, SqlStringLiteralRole.GrammarToken, SqlStringGrammar.StringAggSeparator);
            }
            else if (!TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[2], out delimiter))
                return false;
            string? filterPredicate = null;
            if (parameters.Length == 3)
            {
                if (!TryRenderDecodedFilterPredicate(visitor, analysis, operations, callOperands[3], out var predicate))
                    return false;
                filterPredicate = predicate;
            }
            if (filterPredicate is not null && visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.IfCombinator)
            {
                sql = visitor.Dialect.MakeFilteredStringAgg(stringValue, delimiter, filterPredicate);
                return true;
            }
            sql = visitor.Dialect.MakeStringAgg(stringValue, delimiter);
            if (filterPredicate is not null)
                sql += $"{visitor.Kw(" filter (where ")}{filterPredicate})";
            return true;
        }
        if (directArrayAgg)
        {
            if (parameters.Length is not (1 or 2) || callOperands.Length != parameters.Length + 1)
                return false;
            if (parameters.Length == 2
                && !TryValidateDecodedFilterPredicate(visitor, analysis, operations, callOperands[2]))
                return false;
            string arrayValue;
            if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[1], out arrayValue)
                && !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[1], out arrayValue))
                return false;
            sql = visitor.Dialect.MakeArrayAgg(arrayValue);
            if (parameters.Length == 2)
            {
                if (!TryRenderDecodedFilterPredicate(visitor, analysis, operations, callOperands[2], out var filterPredicate))
                    return false;
                sql += $"{visitor.Kw(" filter (where ")}{filterPredicate})";
            }
            return true;
        }
        if (directCommonVariabilityAggregate)
        {
            if (parameters.Length != 1
                || !TryRenderDecodedAggregateNumericArgument(visitor, analysis, operations, callOperands[1], out var variabilityArgument))
                return false;
            var distinct = method.Name.EndsWith("_distinct", StringComparison.Ordinal);
            var aggregateName = method.Name.Replace("_distinct", string.Empty);
            sql = $"{visitor.Dialect.MakeAggregate(aggregateName)}({(distinct ? visitor.Kw("distinct ") : string.Empty)}{variabilityArgument})";
            return true;
        }
        if (directCommonAverageSumAggregate)
        {
            if (parameters.Length is not (1 or 2) || callOperands.Length != parameters.Length + 1)
                return false;
            var hasFilter = parameters.Length == 2;
            if (hasFilter)
            {
                if (visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.None)
                    throw new NotSupportedException("The FILTER clause is not supported by this provider.");
                if (!TryValidateDecodedFilterPredicate(visitor, analysis, operations, callOperands[2]))
                    return false;
            }
            if (!TryRenderDecodedAggregateNumericArgument(visitor, analysis, operations, callOperands[1], out var averageSumArgument))
                return false;
            var distinct = method.Name.EndsWith("_distinct", StringComparison.Ordinal);
            var aggregateName = method.Name.Replace("_distinct", string.Empty);
            var average = method.Name is nameof(CommonFunctions.avg) or nameof(CommonFunctions.avg_distinct);
            var renderedArgument = average
                ? visitor.Dialect.MakeAverageArgument(averageSumArgument, operations[callOperands[1]].ResultType)
                : averageSumArgument;
            var callSql = $"{visitor.Dialect.MakeAggregate(aggregateName)}({(distinct ? visitor.Kw("distinct ") : string.Empty)}{renderedArgument})";
            if (hasFilter)
            {
                if (!TryRenderDecodedFilterPredicate(visitor, analysis, operations, callOperands[2], out var filterPredicate))
                    return false;
                if (visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.IfCombinator)
                {
                    var combinator = AggregateFilter.CombinatorName(visitor.Dialect, aggregateName);
                    var filtered = $"{combinator}({renderedArgument}, {filterPredicate})";
                    sql = average && visitor.Dialect.WrapsAverageResult
                        ? visitor.Dialect.MakeAverageResult(filtered, renderedArgument, filterPredicate)
                        : filtered;
                    return true;
                }
                var filteredAnsi = $"{callSql}{visitor.Kw(" filter (where ")}{filterPredicate})";
                sql = average && visitor.Dialect.WrapsAverageResult
                    ? visitor.Dialect.MakeAverageResult(filteredAnsi, renderedArgument)
                    : filteredAnsi;
                return true;
            }
            sql = average && visitor.Dialect.WrapsAverageResult
                ? visitor.Dialect.MakeAverageResult(callSql, renderedArgument)
                : callSql;
            return true;
        }
        if (directCommonCountAggregate)
        {
            if (parameters.Length != 1)
                return false;
            var distinct = method.Name.EndsWith("_distinct", StringComparison.Ordinal);
            var big = method.Name.Contains("big", StringComparison.Ordinal);
            var isFilterOverload = parameters[0].ParameterType == typeof(Expression<Func<bool>>);
            if (isFilterOverload)
            {
                if (callOperands.Length != 2)
                    return false;
                if (visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.None)
                    throw new NotSupportedException("The FILTER clause is not supported by this provider.");
                if (!TryValidateDecodedFilterPredicate(visitor, analysis, operations, callOperands[1])
                    || !TryRenderDecodedFilterPredicate(visitor, analysis, operations, callOperands[1], out var filterPredicate))
                    return false;
                string filtered;
                if (visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.IfCombinator)
                {
                    var combinator = AggregateFilter.CombinatorName(visitor.Dialect, "count");
                    filtered = $"{combinator}({filterPredicate})";
                }
                else
                {
                    filtered = $"{visitor.Dialect.MakeCount(false, big)}*){visitor.Kw(" filter (where ")}{filterPredicate})";
                }
                sql = visitor.Dialect.WrapsCountResult ? visitor.Dialect.WrapCount(filtered, big) : filtered;
                return true;
            }
            var arrayOperation = operations[callOperands[1]];
            if (arrayOperation.NodeType != ExpressionType.NewArrayInit || arrayOperation.ArrayElements is not { } elements)
                return false;
            var renderedValues = new List<string>(elements.Length);
            for (var i = 0; i < elements.Length; i++)
            {
                if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, elements[i], out var renderedValue))
                    return false;
                renderedValues.Add(renderedValue);
            }
            var inner = elements.Length == 0 ? "*" : string.Join(", ", renderedValues);
            var countSql = $"{visitor.Dialect.MakeCount(distinct, big)}{inner})";
            sql = visitor.Dialect.WrapsCountResult ? visitor.Dialect.WrapCount(countSql, big) : countSql;
            return true;
        }
        if (directCommonMinMaxAggregate)
        {
            if (parameters.Length is not (1 or 2) || callOperands.Length != parameters.Length + 1)
                return false;
            var hasFilter = parameters.Length == 2;
            if (hasFilter)
            {
                if (visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.None)
                    throw new NotSupportedException("The FILTER clause is not supported by this provider.");
                if (!TryValidateDecodedFilterPredicate(visitor, analysis, operations, callOperands[2]))
                    return false;
            }
            if (!TryRenderDecodedAggregateNumericArgument(visitor, analysis, operations, callOperands[1], out var minMaxArgument))
                return false;
            if (hasFilter)
            {
                if (!TryRenderDecodedFilterPredicate(visitor, analysis, operations, callOperands[2], out var filterPredicate))
                    return false;
                if (visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.IfCombinator)
                {
                    var combinator = AggregateFilter.CombinatorName(visitor.Dialect, method.Name);
                    sql = $"{combinator}({minMaxArgument}, {filterPredicate})";
                    return true;
                }
                sql = $"{method.Name}({minMaxArgument}){visitor.Kw(" filter (where ")}{filterPredicate})";
                return true;
            }
            sql = $"{method.Name}({minMaxArgument})";
            return true;
        }
        if (directAggregate)
        {
            var isRangeAggregate = method.Name is nameof(PostgresFunctions.range_agg)
                or nameof(PostgresFunctions.range_intersect_agg);
            var aggregateArguments = new string[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                if (isRangeAggregate)
                {
                    if (!TryRenderDecodedPostgresRangeOperand(visitor, analysis, operations, callOperands[i + 1], out aggregateArguments[i]))
                        return false;
                }
                else if (!TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[i + 1], out aggregateArguments[i]))
                    return false;
            }
            var aggregateSql = $"{visitor.Dialect.MakeAggregate(method.Name)}({string.Join(", ", aggregateArguments)})";
            sql = visitor.Dialect.MakeArrayResult(method.Name, aggregateSql, method.ReturnType);
            return true;
        }
        if (directCrypto)
        {
            var cryptoArguments = new string[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                if (i == 0
                    && TryRenderDecodedInlineByteArrayArgument(visitor, analysis, operations, callOperands[i + 1], out cryptoArguments[i]))
                    continue;
                if (!TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[i + 1], out cryptoArguments[i]))
                    return false;
            }
            sql = $"{method.Name}({string.Join(", ", cryptoArguments)})";
            return true;
        }
        if (directCrcBigint)
        {
            if (parameters.Length != 1
                || (!TryRenderDecodedArrayArgumentParameter(visitor, analysis, operations, callOperands[1], out var crcArgument)
                    && !TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[1], out crcArgument)))
                return false;
            var sqlName = method.Name == nameof(PostgresFunctions.crc32_bigint) ? "crc32" : "crc32c";
            sql = $"{sqlName}({visitor.Kw("cast(")}{crcArgument}{visitor.Kw(" as ")}bytea))";
            return true;
        }
        if (directPostgresVersionedScalar)
        {
            if (parameters.Length != 1)
                return false;
            string versionedArgument;
            if (method.Name == nameof(PostgresFunctions.casefold))
            {
                if (!TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[1], out versionedArgument))
                    return false;
                sql = $"{method.Name}({visitor.Kw("cast(")}{versionedArgument}{visitor.Kw(" as ")}text))";
            }
            else
            {
                if (!TryRenderDecodedArrayArgumentParameter(visitor, analysis, operations, callOperands[1], out versionedArgument)
                    && !TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[1], out versionedArgument))
                    return false;
                sql = $"{method.Name}({visitor.Kw("cast(")}{versionedArgument}{visitor.Kw(" as ")}bytea))";
            }
            return true;
        }
        if (directErrorOnNull)
        {
            if (parameters.Length != 1
                || !TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[1], out var errorArgument))
                return false;
            sql = $"{method.Name}({errorArgument})";
            return true;
        }
        if (directTid)
        {
            if (parameters.Length != 1
                || !TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[1], out var tidArgument))
                return false;
            sql = $"{method.Name}({visitor.Kw("cast(")}{tidArgument}{visitor.Kw(" as ")}tid))";
            return true;
        }

        if (directVariadic || directConcatWs)
        {
            var leading = method.Name is nameof(CommonFunctions.concat_ws) or nameof(PostgresFunctions.format) ? 1 : 0;
            var variadicParts = new List<string>();
            for (var i = 0; i < leading; i++)
            {
                if (!TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[i + 1], out var leadingSql))
                    return false;
                variadicParts.Add(leadingSql);
            }
            var arrayOperation = operations[callOperands[parameters.Length]];
            if (arrayOperation.NodeType != ExpressionType.NewArrayInit || arrayOperation.ArrayElements is not { } elements)
                return false;
            for (var i = 0; i < elements.Length; i++)
            {
                if (!TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, elements[i], out var elementSql))
                    return false;
                variadicParts.Add(elementSql);
            }
            sql = directConcatWs
                ? visitor.Dialect.ScalarFunctions!.Render(method.Name, variadicParts)
                : $"{method.Name}({string.Join(", ", variadicParts)})";
            return true;
        }

        if (directSetseed)
        {
            if (parameters.Length != 1
                || !TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[1], out var seed))
                return false;
            sql = $"setseed({seed})";
            return true;
        }
        if (directPostgresHelper)
        {
            var helperArguments = new string[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
                if (!TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[i + 1], out helperArguments[i]))
                    return false;
            switch (method.Name)
            {
                case nameof(PostgresFunctions.pg_typeof) when parameters.Length == 1:
                    sql = $"{visitor.Kw("cast(pg_typeof(")}{helperArguments[0]}{visitor.Kw(") as ")}{visitor.Dialect.MakeTypeName(typeof(string))})";
                    return true;
                case nameof(PostgresFunctions.make_interval) when parameters.Length == 6:
                    var builder = new System.Text.StringBuilder("make_interval(");
                    for (var i = 0; i < helperArguments.Length; i++)
                    {
                        if (i == 2)
                            builder.Append(", 0");
                        if (i > 0)
                            builder.Append(", ");
                        builder.Append(helperArguments[i]);
                    }
                    sql = builder.Append(')').ToString();
                    return true;
                case nameof(PostgresFunctions.date_bin) when parameters.Length == 3:
                    sql = $"date_bin({visitor.Kw("cast(")}{helperArguments[0]}{visitor.Kw(" as ")}interval), {helperArguments[1]}, {helperArguments[2]})";
                    return true;
                case nameof(PostgresFunctions.nextval) or nameof(PostgresFunctions.currval) when parameters.Length == 1:
                    sql = $"{method.Name}({visitor.Kw("cast(")}{helperArguments[0]}{visitor.Kw(" as ")}regclass))";
                    return true;
                case nameof(PostgresFunctions.setval) when parameters.Length == 2:
                    sql = $"setval({visitor.Kw("cast(")}{helperArguments[0]}{visitor.Kw(" as ")}regclass), {helperArguments[1]})";
                    return true;
                case nameof(PostgresFunctions.lastval) when parameters.Length == 0:
                    sql = "lastval()";
                    return true;
                default:
                    return false;
            }
        }

        if (directKeyword)
        {
            if (parameters.Length != 0 || callOperands.Length != 1)
                return false;
            sql = method.Name;
            return true;
        }

        if (directMath && method.Name == nameof(PostgresFunctions.random) && parameters.Length == 2)
        {
            if (visitor.Dialect is not SqlDialectBase { SupportsTemporalRandom: true })
                throw new NotSupportedException("Temporal random(min, max) requires a PostgreSQL dialect configured for version 19 or later.");

            var type = method.ReturnType == typeof(DateOnly?) ? "date"
                : method.ReturnType == typeof(DateTime?) ? "timestamp"
                : "timestamptz";
            var parts = new string[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                if (!TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[i + 1], out var argument))
                    return false;
                parts[i] = $"{visitor.Kw("cast(")}{argument}{visitor.Kw(" as ")}{type})";
            }
            sql = $"random({string.Join(", ", parts)})";
            return true;
        }

        string? normalizationForm = null;
        if (method.Name == nameof(PostgresFunctions.normalize) && parameters.Length == 2)
        {
            var formOperation = operations[callOperands[2]];
            var form = formOperation.NodeType == ExpressionType.Constant
                && formOperation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: string or char }
                ? formOperation.Operand.LiteralValue switch
                {
                    string value => value,
                    char value => value.ToString(),
                    _ => null,
                }
                : null;
            normalizationForm = CrossProviderScalarTranslator.RenderNormalizationForm(form);
        }

        var rendered = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            if (i == 1 && normalizationForm is not null)
            {
                rendered[i] = normalizationForm;
                continue;
            }
            if (!TryRenderDecodedProviderScalarOperand(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                return false;
        }

        if (directTextSearch)
        {
            sql = method.Name == nameof(PostgresFunctions.ts_match)
                ? $"({rendered[0]} @@ {rendered[1]})"
                : $"{method.Name}({string.Join(", ", rendered)})";
            return true;
        }
        if (directMath)
        {
            sql = visitor.Dialect.MakeMathFunction(method.Name, rendered);
            return true;
        }
        sql = directExtended
            ? $"{method.Name}({string.Join(", ", rendered)})"
            : visitor.Dialect.ScalarFunctions!.Render(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedPostgresRangeCall(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (method.DeclaringType != typeof(PostgresFunctions) || method.IsStatic)
            return false;
        var sqlOperator = method.Name switch
        {
            nameof(PostgresFunctions.overlaps) => "&&",
            nameof(PostgresFunctions.range_contains) => "@>",
            nameof(PostgresFunctions.range_contained_by) => "<@",
            nameof(PostgresFunctions.range_union) => "+",
            nameof(PostgresFunctions.range_intersection) => "*",
            nameof(PostgresFunctions.range_difference) => "-",
            nameof(PostgresFunctions.range_adjacent) => "-|-",
            nameof(PostgresFunctions.range_strictly_left_of) => "<<",
            nameof(PostgresFunctions.range_strictly_right_of) => ">>",
            nameof(PostgresFunctions.range_not_extend_right_of) => "&<",
            nameof(PostgresFunctions.range_not_extend_left_of) => "&>",
            _ => null,
        };
        var isEmptyRange = method.Name == nameof(PostgresFunctions.empty_range);
        var isFunction = method.Name is nameof(PostgresFunctions.isempty)
            or nameof(PostgresFunctions.lower)
            or nameof(PostgresFunctions.upper)
            or nameof(PostgresFunctions.lower_inc)
            or nameof(PostgresFunctions.upper_inc)
            or nameof(PostgresFunctions.lower_inf)
            or nameof(PostgresFunctions.upper_inf)
            or nameof(PostgresFunctions.int4range)
            or nameof(PostgresFunctions.int8range)
            or nameof(PostgresFunctions.numrange)
            or nameof(PostgresFunctions.tsrange)
            or nameof(PostgresFunctions.tstzrange)
            or nameof(PostgresFunctions.daterange)
            or nameof(PostgresFunctions.range_merge)
            or nameof(PostgresFunctions.multirange);
        if (sqlOperator is null && !isFunction && !isEmptyRange)
            return false;

        if (HasDecodedRangeColumnsPairOperand(visitor, operations, callOperands))
            return false;

        PostgresRangeSqlTranslator.RequireRanges(visitor);
        var parameters = method.GetParameters();
        if (isEmptyRange)
        {
            if (parameters.Length != 0 || callOperands.Length != 1
                || method.GetGenericArguments() is not [var elementType])
                return false;
            var rangeType = typeof(Range<>).MakeGenericType(elementType);
            sql = "'empty'::" + visitor.Dialect.MakeTypeName(rangeType);
            return true;
        }

        if ((sqlOperator is not null && parameters.Length != 2)
            || (sqlOperator is null && parameters.Length is < 1 or > 3)
            || callOperands.Length != parameters.Length + 1)
            return false;
        if (validateOnly)
            return true;

        var arguments = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            if (!TryRenderDecodedPostgresRangeOperand(visitor, analysis, operations, callOperands[i + 1], out arguments[i]))
                return false;
        }

        sql = sqlOperator is not null
            ? $"({arguments[0]} {sqlOperator} {arguments[1]})"
            : $"{method.Name}({string.Join(", ", arguments)})";
        return true;
    }

    private static bool HasDecodedRangeColumnsPairOperand(BaseExpressionVisitor visitor, IrOperation[] operations,
        int[] callOperands)
    {
        IEntityMetadata? fallback = visitor.EntityType is { } entityType
            && DataContextCache.Metadata.TryGetValue(entityType, out var metadata)
            ? metadata
            : null;
        var pending = new Stack<int>();
        foreach (var operand in callOperands)
            pending.Push(operand);
        var visited = new HashSet<int>();
        while (pending.Count > 0)
        {
            var index = pending.Pop();
            if ((uint)index >= (uint)operations.Length || !visited.Add(index))
                continue;
            var operation = operations[index];
            if (operation.Symbol is PropertyInfo property
                && (operation.NodeType == ExpressionType.MemberAccess
                    || operation.Operand is { Kind: IrOperandKind.Column })
                && MemberTranslator.ResolveProperty(property, fallback)?.RangeColumns is not null)
                return true;
            if (operation.ChildIndex is int child)
                pending.Push(child);
            if (operation.RightChildIndex is int right)
                pending.Push(right);
            if (operation.FalseChildIndex is int whenFalse)
                pending.Push(whenFalse);
            if (operation.LookupKeyIndex is int lookup)
                pending.Push(lookup);
            if (operation.CallOperands is { } nestedCallOperands)
                foreach (var nestedOperand in nestedCallOperands)
                    pending.Push(nestedOperand);
            if (operation.ConstructorOperands is { } constructorOperands)
                foreach (var constructorOperand in constructorOperands)
                    pending.Push(constructorOperand);
            if (operation.ArrayElements is { } elements)
                foreach (var element in elements)
                    pending.Push(element);
        }
        return false;
    }

    private static bool TryRenderDecodedPostgresRangeOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var operation = operations[operandIndex];
        if (RangeTypeFacts.IsRange(operation.ResultType))
        {
            if (operation.Operand is { Kind: IrOperandKind.Column, Member: PropertyInfo property,
                SourceType: { } source, ProjectionSlot: null, AliasOrdinal: -1 })
            {
                var column = MemberTranslator.ResolveRangeColumnsMember(visitor, property)
                    ?? property.GetPropertyColumnName(visitor.Options, source);
                if (string.IsNullOrEmpty(column))
                    return false;
                using var target = visitor.Clone();
                if (visitor.ColumnsProvider.HasAliases && !visitor.DontNeedAlias)
                {
                    if (visitor.ColumnsProvider.FindQueryCommand(source, visitor.IncludeNestedSources).Item2 is not null
                        || visitor.AliasProvider?.FindAlias(visitor.Dim) is not string alias)
                        return false;
                    target.Builder!.Append(alias).Append('.');
                }
                MemberTranslator.AppendColumn(target, column,
                    MemberTranslator.ResolveCollation(visitor, source, property));
                sql = target.ToString();
                return true;
            }
            if (operation.Operand is { Kind: IrOperandKind.CaptureSlot })
                return TryRenderDecodedScalarCaptureParameter(visitor, analysis, operations, operandIndex, out sql);
            if (operation.NodeType == ExpressionType.Call && operation.HasCallReceiver
                && operation.Symbol is MethodInfo nestedRange
                && nestedRange.DeclaringType == typeof(PostgresFunctions) && !nestedRange.IsStatic
                && operation.CallOperands is { } nestedRangeOperands
                && TryRenderDecodedPostgresRangeCall(visitor, analysis, operations, nestedRange, nestedRangeOperands, out sql))
                return true;
            if (operation.NodeType == ExpressionType.New
                && operation.Symbol is ConstructorInfo rangeConstructor
                && rangeConstructor.DeclaringType == operation.ResultType
                && TryRenderDecodedPostgresRangeConstructorParameter(visitor, operations, operandIndex, out sql))
                return true;
            return TryRenderPureOperand(visitor, operations, operation, out sql);
        }
        if (RangeTypeFacts.IsRangeArray(operation.ResultType))
        {
            if (operation.NodeType == ExpressionType.Call && operation.HasCallReceiver
                && operation.Symbol is MethodInfo nestedArrayRange
                && nestedArrayRange.DeclaringType == typeof(PostgresFunctions) && !nestedArrayRange.IsStatic
                && operation.CallOperands is { } nestedArrayRangeOperands
                && TryRenderDecodedPostgresRangeCall(visitor, analysis, operations, nestedArrayRange, nestedArrayRangeOperands, out sql))
                return true;
            if (TryRenderDecodedPostgresRangeArrayParameter(visitor, operations, operandIndex, out sql))
                return true;
            return TryRenderDecodedArrayParameter(visitor, analysis, operations, operandIndex, out sql);
        }
        var scalar = operation;
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            scalar = operations[child];
        if (scalar.Operand is { Kind: IrOperandKind.Literal, LiteralValue: not null } &&
            Nullable.GetUnderlyingType(scalar.ResultType) is { } underlying)
        {
            using var target = visitor.Clone();
            if (target.TryEmitValue(underlying, scalar.Operand.LiteralValue))
            {
                sql = target.ToString();
                return true;
            }
        }
        return TryRenderPureOperand(visitor, operations, scalar, out sql)
            || TryRenderDecodedScalarCaptureParameter(visitor, analysis, operations, operandIndex, out sql)
            || TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryRenderDecodedPostgresRangeConstructorParameter(BaseExpressionVisitor visitor,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        if (!TryReadDecodedStableRangeValue(operations, operandIndex, out var value) || value is null)
            return false;
        using var foldedVisitor = visitor.Clone();
        foldedVisitor.EmitPreparedFoldedParameter(value, stable: true, source: null);
        sql = foldedVisitor.ToString();
        return true;
    }

    private static bool TryRenderDecodedPostgresRangeArrayParameter(BaseExpressionVisitor visitor,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var operation = operations[operandIndex];
        if (operation.NodeType != ExpressionType.NewArrayInit
            || operation.ArrayElements is not { } elements
            || !RangeTypeFacts.IsRangeArray(operation.ResultType)
            || operation.ResultType.GetArrayRank() != 1)
            return false;
        var elementType = operation.ResultType.GetElementType()!;
        var folded = System.Array.CreateInstance(elementType, elements.Length);
        for (var i = 0; i < elements.Length; i++)
        {
            if (!TryReadDecodedStableRangeValue(operations, elements[i], out var item)
                || item is null
                || !elementType.IsInstanceOfType(item))
                return false;
            folded.SetValue(item, i);
        }
        using var foldedVisitor = visitor.Clone();
        var name = foldedVisitor.ParameterProvider.GetParamName();
        var parameter = new Parameter(name, folded)
        {
            Source = ParameterSource.TryCreate(Expression.Constant(folded, operation.ResultType))
        };
        foldedVisitor.Params.Add(parameter);
        foldedVisitor.EmitParameter(parameter);
        sql = foldedVisitor.ToString();
        return true;
    }

    private static bool TryReadDecodedStableRangeValue(IrOperation[] operations, int operandIndex, out object? value)
    {
        value = null;
        if ((uint)operandIndex >= (uint)operations.Length)
            return false;
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            operation = operations[child];
        }
        if (operation.NodeType == ExpressionType.Constant
            && operation.Operand is { Kind: IrOperandKind.Literal })
        {
            value = operation.Operand.LiteralValue;
            return true;
        }
        if (operation.NodeType != ExpressionType.New
            || operation.Symbol is not ConstructorInfo constructor
            || constructor.DeclaringType != operation.ResultType
            || !RangeTypeFacts.TryGetRangeBoundType(operation.ResultType, out _)
            && !RangeTypeFacts.IsRangeArray(operation.ResultType)
            || operation.ConstructorOperands is not { } operandIndices)
            return false;
        var parameters = constructor.GetParameters();
        if (parameters.Length != operandIndices.Length)
            return false;
        var arguments = new object?[operandIndices.Length];
        for (var i = 0; i < arguments.Length; i++)
        {
            if (!TryReadDecodedStableRangeValue(operations, operandIndices[i], out arguments[i]))
                return false;
            if (arguments[i] is null)
            {
                if (parameters[i].ParameterType.IsValueType
                    && Nullable.GetUnderlyingType(parameters[i].ParameterType) is null)
                    return false;
                continue;
            }
            var targetType = Nullable.GetUnderlyingType(parameters[i].ParameterType)
                ?? parameters[i].ParameterType;
            if (!targetType.IsInstanceOfType(arguments[i]))
                return false;
        }
        try
        {
            value = constructor.Invoke(arguments);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryRenderDecodedPostgresOrderedSetAggregate(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql,
        bool validateOnly = false)
    {
        sql = "";
        if (method.DeclaringType != typeof(PostgresFunctions) || method.IsStatic)
            return false;
        var isPercentileCont = method.Name == nameof(PostgresFunctions.percentile_cont);
        var isPercentileDisc = method.Name == nameof(PostgresFunctions.percentile_disc);
        var isMedian = method.Name == nameof(PostgresFunctions.median);
        var isMode = method.Name == nameof(PostgresFunctions.mode);
        var isGenericPercentile = method.Name == nameof(PostgresFunctions.percentile);
        if (!isPercentileCont && !isPercentileDisc && !isMedian && !isMode && !isGenericPercentile)
            return false;
        var hasFraction = isPercentileCont || isPercentileDisc || isGenericPercentile;
        var parameters = method.GetParameters();
        if (parameters.Length != (hasFraction ? 2 : 1) || callOperands.Length != parameters.Length + 1)
            return false;
        if (isGenericPercentile)
            throw new NotSupportedException("The percentile function is not supported by PostgreSQL.");
        if (!visitor.Dialect.SupportsOrderedAggregates || (hasFraction && !visitor.Dialect.SupportsOrderedPercentiles))
            throw new NotSupportedException(
                "The ordered-set aggregates (percentile_cont/percentile_disc/mode) are not supported by this provider.");
        if (hasFraction)
        {
            var provider = AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect);
            var fractionIndex = callOperands[1];
            var fractionScalar = operations[fractionIndex];
            while (fractionScalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                && fractionScalar.OperatorMethod is null
                && fractionScalar.ChildIndex is int fractionChild
                && (uint)fractionChild < (uint)operations.Length)
                fractionScalar = operations[fractionChild];
            if ((ReferencesQueryOperand(operations, fractionIndex)
                    && fractionScalar.Operand.Kind != IrOperandKind.PositionalParameter)
                || !TryReadDecodedFraction(visitor, analysis, operations, fractionIndex, out var fraction))
                throw new NotSupportedException(
                    $"The fraction for {method.Name} on {provider} must be a constant or a captured scalar.");
            AdvancedAggregateTranslator.ValidateFraction(fraction, method.Name, provider);
        }
        var orderIndex = callOperands[hasFraction ? 2 : 1];
        if (!TryReadDecodedZeroParameterLambdaBody(operations, orderIndex, out var orderBody))
            return false;
        var orderType = Nullable.GetUnderlyingType(operations[orderBody].ResultType)
            ?? operations[orderBody].ResultType;
        if ((isPercentileCont || isMedian) && orderType != typeof(double) && orderType != typeof(float))
            throw new NotSupportedException(
                "The percentile_cont function on PostgreSQL requires a floating-point sort expression.");
        if (validateOnly)
            return true;
        var fractionSql = "";
        if (hasFraction
            && !TryRenderDecodedAggregateOperand(visitor, analysis, operations, callOperands[1], out fractionSql))
            return false;
        if (!TryRenderDecodedMapLambdaBody(visitor, analysis, operations, orderBody, out var orderSql))
            return false;
        var aggregate = isMedian
            ? "percentile_cont(0.5)"
            : isMode
                ? "mode()"
                : $"{method.Name}({fractionSql})";
        sql = visitor.Dialect.MakeWithinGroup(aggregate, orderSql, visitor.KeywordCase);
        return true;
    }

    private static bool TryReadDecodedZeroParameterLambdaBody(IrOperation[] operations, int operandIndex, out int bodyIndex)
    {
        bodyIndex = -1;
        if ((uint)operandIndex >= (uint)operations.Length)
            return false;
        var operation = operations[operandIndex];
        if (operation.NodeType == ExpressionType.Quote
            && operation.ChildIndex is int quoted
            && (uint)quoted < (uint)operations.Length)
            operation = operations[quoted];
        if (operation.NodeType != ExpressionType.Lambda
            || operation.ParameterTypes is not { Length: 0 }
            || operation.ChildIndex is not int body
            || (uint)body >= (uint)operations.Length)
            return false;
        bodyIndex = body;
        return true;
    }

    private static bool TryGetDecodedEnum<TEnum>(IrOperation[] operations, int operandIndex, out TEnum value)
        where TEnum : struct, Enum
    {
        value = default;
        var scalar = operations[operandIndex];
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            scalar = operations[child];
        if (scalar.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: not null } literalOperand)
            return false;
        var raw = literalOperand.LiteralValue;
        if (raw.GetType() == typeof(TEnum))
        {
            value = (TEnum)raw;
            return true;
        }
        if (raw.GetType().IsEnum || raw is sbyte or byte or short or ushort or int or uint or long or ulong)
        {
            try
            {
                value = (TEnum)Enum.ToObject(typeof(TEnum), raw);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
        return false;
    }

    private static bool TryRenderDecodedPlainVectorOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var scalar = operations[operandIndex];
        var scalarIndex = operandIndex;
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            scalarIndex = child;
            scalar = operations[child];
        }
        if (scalar.Operand is { Kind: IrOperandKind.Column })
            return TryRenderDecodedString(visitor, operations, scalar, false, out sql, scalar.ResultType);
        if (scalar.Operand is { Kind: IrOperandKind.CaptureSlot })
            return TryRenderDecodedScalarCaptureParameter(visitor, analysis, operations, scalarIndex, out sql);
        return TryRenderPureOperand(visitor, operations, scalar, out sql);
    }

    private static bool TryRenderDecodedVectorDistanceMarker(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        if (method.DeclaringType != typeof(SqlFunctions) || !method.IsStatic
            || method.Name is not (nameof(SqlFunctions.VectorDistance) or nameof(SqlFunctions.VectorSearchDistance)))
            return false;
        var isSearch = method.Name == nameof(SqlFunctions.VectorSearchDistance);
        var parameters = method.GetParameters();
        if (parameters.Length != (isSearch ? 4 : 3) || callOperands.Length != parameters.Length)
            return false;

        if (!visitor.Dialect.SupportsVectorSearch)
        {
            var unsupportedReason = visitor.Dialect.SqlServerFunctions?.GetUnsupportedReason("vector_distance");
            throw new NotSupportedException(
                unsupportedReason
                ?? $"Vector distance and nearest-neighbor search are not supported by the {visitor.Dialect.GetType().Name} provider.");
        }

        if (!TryGetDecodedEnum(operations, callOperands[2], out VectorDistanceMetric metric))
            throw new NotSupportedException(
                "SqlFunctions.VectorDistance requires a constant VectorDistanceMetric so the provider can select the matching operator.");

        var exactSearch = false;
        var exactPostgresSearch = false;
        if (isSearch)
        {
            if (!TryGetDecodedEnum(operations, callOperands[3], out VectorSearchMode mode))
                throw new NotSupportedException(
                    "VectorSearch requires a constant VectorSearchMode so the provider can preserve the requested search semantics.");

            exactSearch = mode == VectorSearchMode.Exact;
            exactPostgresSearch = exactSearch && visitor.Dialect.SupportsExtendedScalarFunctions;
        }

        if (visitor.Dialect.SqlServerFunctions is { } sqlServerFunctions)
        {
            var sqlServerMetric = metric switch
            {
                VectorDistanceMetric.Cosine => "cosine",
                VectorDistanceMetric.DotProduct => "dot",
                VectorDistanceMetric.Euclidean => "euclidean",
                _ => throw new NotSupportedException($"The vector distance metric '{metric}' is not supported by SQL Server.")
            };
            if (!TryRenderDecodedPlainVectorOperand(visitor, analysis, operations, callOperands[0], out var left)
                || !TryRenderDecodedPlainVectorOperand(visitor, analysis, operations, callOperands[1], out var right))
                return false;
            sql = sqlServerFunctions.Render("vector_distance", [$"'{sqlServerMetric}'", left, right]);
            return true;
        }

        if (exactSearch && !visitor.Dialect.SupportsExtendedScalarFunctions)
            throw new NotSupportedException(
                "Exact vector search requires PostgreSQL pgvector distance functions or SQL Server VECTOR_DISTANCE.");

        if (exactPostgresSearch)
        {
            var functionName = metric switch
            {
                VectorDistanceMetric.Cosine => "cosine_distance",
                VectorDistanceMetric.Euclidean => "l2_distance",
                VectorDistanceMetric.DotProduct => "negative_inner_product",
                _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "The vector distance metric is not supported.")
            };
            if (!TryRenderDecodedPostgresVectorOperand(visitor, analysis, operations, callOperands[0], out var searchLeft)
                || !TryRenderDecodedPostgresVectorOperand(visitor, analysis, operations, callOperands[1], out var searchRight))
                return false;
            sql = $"{functionName}({searchLeft}, {searchRight})";
            return true;
        }

        var sqlOperator = metric switch
        {
            VectorDistanceMetric.Cosine => "<=>",
            VectorDistanceMetric.Euclidean => "<->",
            VectorDistanceMetric.DotProduct => "<#>",
            _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "The vector distance metric is not supported.")
        };
        if (!TryRenderDecodedPostgresVectorOperand(visitor, analysis, operations, callOperands[0], out var operatorLeft)
            || !TryRenderDecodedPostgresVectorOperand(visitor, analysis, operations, callOperands[1], out var operatorRight))
            return false;
        sql = $"({operatorLeft} {sqlOperator} {operatorRight})";
        return true;
    }

    private static bool TryRenderDecodedPostgresVectorCall(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (method.DeclaringType != typeof(PostgresFunctions) || method.IsStatic
            || method.Name is not (nameof(PostgresFunctions.l2_distance)
                or nameof(PostgresFunctions.cosine_distance)
                or nameof(PostgresFunctions.negative_inner_product)
                or nameof(PostgresFunctions.l1_distance)
                or nameof(PostgresFunctions.hamming_distance)
                or nameof(PostgresFunctions.jaccard_distance)
                or nameof(PostgresFunctions.vector_add)
                or nameof(PostgresFunctions.vector_subtract)
                or nameof(PostgresFunctions.vector_multiply)
                or nameof(PostgresFunctions.vector_concat)
                or nameof(PostgresFunctions.vector_dims)
                or nameof(PostgresFunctions.vector_norm)
                or nameof(PostgresFunctions.l2_norm)
                or nameof(PostgresFunctions.l2_normalize)
                or nameof(PostgresFunctions.subvector)
                or nameof(PostgresFunctions.binary_quantize)))
            return false;

        if (!visitor.Dialect.SupportsExtendedScalarFunctions)
            throw new NotSupportedException("pgvector functions require PostgreSQL.");

        var parameters = method.GetParameters();
        if (parameters.Length is < 1 or > 3 || callOperands.Length != parameters.Length + 1)
            return false;
        if (validateOnly)
            return true;
        var sqlOperator = method.Name switch
        {
            nameof(PostgresFunctions.l2_distance) => "<->",
            nameof(PostgresFunctions.cosine_distance) => "<=>",
            nameof(PostgresFunctions.negative_inner_product) => "<#>",
            nameof(PostgresFunctions.l1_distance) => "<+>",
            nameof(PostgresFunctions.hamming_distance) => "<~>",
            nameof(PostgresFunctions.jaccard_distance) => "<%>",
            nameof(PostgresFunctions.vector_add) => "+",
            nameof(PostgresFunctions.vector_subtract) => "-",
            nameof(PostgresFunctions.vector_multiply) => "*",
            nameof(PostgresFunctions.vector_concat) => "||",
            _ => null,
        };

        var arguments = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            if (!TryRenderDecodedPostgresVectorOperand(visitor, analysis, operations, callOperands[i + 1], out arguments[i]))
                return false;
        }

        sql = sqlOperator is not null
            ? $"({arguments[0]} {sqlOperator} {arguments[1]})"
            : $"{method.Name}({string.Join(", ", arguments)})";
        return true;
    }

    private static bool TryRenderDecodedPostgresVectorOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var operation = operations[operandIndex];
        var realType = Nullable.GetUnderlyingType(operation.ResultType) ?? operation.ResultType;
        if (!TypeFacts.IsPostgresVectorType(realType))
        {
            return TryRenderPureOperand(visitor, operations, operation, out sql)
                || TryRenderDecodedScalarCaptureParameter(visitor, analysis, operations, operandIndex, out sql)
                || TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);
        }

        string operandSql;
        if (operation.Operand is { Kind: IrOperandKind.Column })
        {
            if (!TryRenderDecodedString(visitor, operations, operation, false, out operandSql, operation.ResultType))
                return false;
        }
        else if (operation.Operand is { Kind: IrOperandKind.CaptureSlot })
        {
            if (!TryRenderDecodedScalarCaptureParameter(visitor, analysis, operations, operandIndex, out operandSql))
                return false;
        }
        else if (operation.NodeType == ExpressionType.Call && operation.HasCallReceiver
            && ReferencesQueryOperand(operations, operandIndex)
            && operation.Symbol is MethodInfo nestedVector
            && nestedVector.DeclaringType == typeof(PostgresFunctions) && !nestedVector.IsStatic
            && operation.CallOperands is { } nestedVectorOperands
            && TryRenderDecodedPostgresVectorCall(visitor, analysis, operations, nestedVector, nestedVectorOperands, out operandSql))
        {
        }
        else if (!TryRenderPureOperand(visitor, operations, operation, out operandSql))
            return false;

        if (!ReferencesQueryOperand(operations, operandIndex)
            && visitor.Dialect.MakeTypeName(realType) is var typeName
            && typeName is "vector" or "halfvec" or "sparsevec" or "vector[]" or "halfvec[]" or "sparsevec[]")
        {
            sql = $"{visitor.Kw("cast(")}{operandSql}{visitor.Kw(" as ")}{typeName})";
            return true;
        }

        sql = operandSql;
        return true;
    }

    private static bool ReferencesQueryOperand(IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        switch (operation.Operand.Kind)
        {
            case IrOperandKind.Column:
            case IrOperandKind.EntitySource:
            case IrOperandKind.NavigationAlias:
            case IrOperandKind.PositionalParameter:
                return true;
            case IrOperandKind.CaptureSlot:
            case IrOperandKind.Literal:
            case IrOperandKind.StaticMember:
                return false;
        }
        if (operation.ChildIndex is int child && ReferencesQueryOperand(operations, child))
            return true;
        if (operation.RightChildIndex is int right && ReferencesQueryOperand(operations, right))
            return true;
        if (operation.CallOperands is { } callOperands)
            foreach (var argument in callOperands)
                if (ReferencesQueryOperand(operations, argument))
                    return true;
        if (operation.ConstructorOperands is { } constructorOperands)
            foreach (var argument in constructorOperands)
                if (ReferencesQueryOperand(operations, argument))
                    return true;
        if (operation.ArrayElements is { } elements)
            foreach (var element in elements)
                if (ReferencesQueryOperand(operations, element))
                    return true;
        return operation.LookupKeyIndex is int key && ReferencesQueryOperand(operations, key);
    }

    private static bool TryRenderDecodedLikeOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, bool suppressCollation, out string sql)
    {
        if (suppressCollation && !visitor.SuppressColumnCollation)
        {
            visitor.SuppressColumnCollation = true;
            try
            {
                return TryRenderDecodedLikeOperand(visitor, analysis, operations, operandIndex, suppressCollation, out sql);
            }
            finally
            {
                visitor.SuppressColumnCollation = false;
            }
        }
        if (TryRenderDecodedString(visitor, operations, operations[operandIndex], suppressCollation, out sql,
            analysis: analysis))
            return true;
        return TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryRenderStringArgument(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, LikePosition? position, out string sql, out bool escaped)
    {
        escaped = false;
        sql = "";
        var (prefix, suffix) = position is { } match ? StringFunctionTranslator.LikeAffixes(match) : ("", "");
        var operation = operations[operandIndex];
        var operand = operation.Operand;
        if (operand is { Kind: IrOperandKind.Literal, LiteralValue: string literal })
        {
            var value = position is not null ? SqlLiteral.EscapeLikeWildcards(literal) : literal;
            escaped = value != literal;
            sql = position is not null ? visitor.RenderStringLiteral(prefix + value + suffix, SqlStringLiteralRole.LikePattern)
                : visitor.RenderStringLiteral(value);
            return true;
        }

        if (analysis.FindComputedSource(operation.InstructionIndex) is { } computed
            && InvocationSlotBinder.TryResolveSourceHandles(computed, analysis.Captures, analysis.Handles, out var handles)
            && ReferenceEquals(visitor.QueryProvider, analysis.CommandRef)
            && computed.TryEvaluate(analysis.CommandRef, handles, out var computedValue)
            && computedValue is string computedText)
        {
            using var computedArgumentVisitor = visitor.Clone();
            computedArgumentVisitor.EmitPreparedFoldedParameter(computedText, stable: false, computed);
            sql = position is not null
                ? StringFunctionTranslator.BuildRuntimeLikePattern(visitor, computedArgumentVisitor.ToString(), prefix, suffix)
                : computedArgumentVisitor.ToString();
            return true;
        }

        if (operand is { Kind: IrOperandKind.CaptureSlot, ValueType: var captureType, SlotIndex: var slot }
            && captureType == typeof(string)
            && (uint)slot < (uint)analysis.Captures.Length
            && (uint)slot < (uint)analysis.SlotSources.Length)
        {
            using var argumentVisitor = visitor.Clone();
            new Operand(typeof(string), null, null, null, slot).Emit(argumentVisitor, analysis);
            sql = position is not null
                ? StringFunctionTranslator.BuildRuntimeLikePattern(visitor, argumentVisitor.ToString(), prefix, suffix)
                : argumentVisitor.ToString();
            return true;
        }

        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out var rendered))
            return false;
        sql = position is not null
            ? StringFunctionTranslator.BuildRuntimeLikePattern(visitor, rendered, prefix, suffix)
            : rendered;
        return true;
    }

    private static bool TryRenderDecodedCollateCall(BaseExpressionVisitor visitor, QueryAnalysis? analysis,
        IrOperation[] operations, IrOperation operation, out string sql)
    {
        sql = "";
        if (operation.Symbol is not MethodInfo { DeclaringType: var owner, Name: nameof(CommonFunctions.collate), IsStatic: false }
            || owner != typeof(CommonFunctions)
            || !operation.HasCallReceiver
            || operation.CallOperands is not [_, var operandIndex, var identifierIndex])
            return false;
        if (operations[identifierIndex].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string collation })
            throw new NotSupportedException("The SqlFunctions.Sql.collate collation name must be a constant string.");
        if (!visitor.Dialect.SupportsCollation)
            throw new NotSupportedException("Per-expression collation (SqlFunctions.Sql.collate) is not supported by this provider.");
        using var renderer = visitor.Clone();
        renderer.SuppressColumnCollation = true;
        if (!TryRenderDecodedString(renderer, operations, operations[operandIndex], true, out var value)
            && (analysis is null
                || !TryRenderDecodedStringConstructorCount(renderer, analysis, operations, operandIndex, out value)))
            return false;
        sql = visitor.Dialect.MakeCollate(value, collation, visitor.KeywordCase);
        return true;
    }

    private static bool TryRenderDecodedString(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation operation, bool suppressCollation, out string sql, Type? admittedColumnType = null,
        QueryAnalysis? analysis = null)
    {
        if (suppressCollation && !visitor.SuppressColumnCollation)
        {
            visitor.SuppressColumnCollation = true;
            try
            {
                return TryRenderDecodedString(visitor, operations, operation, suppressCollation, out sql,
                    admittedColumnType, analysis);
            }
            finally
            {
                visitor.SuppressColumnCollation = false;
            }
        }
        if (operation.ResultType == typeof(string) && TryRenderRegex(visitor, null, operations, operation, out sql))
            return true;

        if (operation.NodeType == ExpressionType.Call
            && TryRenderScalarCall(visitor, operations, operation, out sql))
            return true;

        sql = "";
        if (TryRenderDecodedPositionalParameter(visitor, operation.Operand, out sql))
            return true;
        if (operation.Symbol is MethodInfo { DeclaringType: var collateOwner, Name: nameof(CommonFunctions.collate) }
            && collateOwner == typeof(CommonFunctions))
            return TryRenderDecodedCollateCall(visitor, analysis, operations, operation, out sql);

        if (operation.Operand is not { Kind: IrOperandKind.Column, ValueType: var type,
                Member: PropertyInfo property, SourceType: { } source } columnOperand
            || !(type == admittedColumnType || type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime)
                || (type?.IsPrimitive == true && type != typeof(bool) && type != typeof(char)))
            || MemberTranslator.ResolveConverter(visitor, property) is not null)
            return false;
        string? alias = null;
        QueryCommand? derived = null;
        if (columnOperand.ProjectionSlot is int slot)
        {
            if (columnOperand.ProjectionType != visitor.EntityType || visitor.DontNeedAlias
                || visitor.SourceProvider is not IOuterSlotSourceRegistry frame)
                return false;
            var occurrence = ProjectionAliasCache.GetOccurrence(visitor.EntityType, slot - 1);
            var sourceIndex = frame.ResolveProjectionSlotSourceIndex(visitor.EntityType, slot)
                ?? visitor.ColumnsProvider.FindAlias(source, occurrence, false, visitor.IncludeNestedSources);
            if (sourceIndex is not int index)
                return false;
            derived = frame.FindSourceCommand(index);
            alias = visitor.AliasProvider?.FindAlias(index);
            if (alias is null)
                return false;
        }
        else if (columnOperand.AliasOrdinal >= 0)
        {
            if (visitor.DontNeedAlias || (analysis?.CommandRef.Joins ?? (visitor.QueryProvider as QueryCommand)?.Joins) is not { } joins)
                return false;
            var ordinal = columnOperand.AliasOrdinal;
            foreach (var join in joins)
            {
                if (join.SourceParameter is not { } parameter || ordinal-- != 0)
                    continue;
                // The token addresses the preparation's ordered parameter list, not a SQL
                // alias index. Resolve that occurrence in the active renderer scope.
                if (parameter.Type != source
                    || visitor.ColumnsProvider.FindInScopeQueryCommand(parameter, false) is not { Command: null } entry)
                    return false;
                alias = visitor.AliasProvider?.FindAlias(entry.Index);
                break;
            }
            if (alias is null)
                return false;
        }
        else
        {
            if (source != visitor.EntityType)
                return false;
            var (index, inner) = visitor.ColumnsProvider.FindQueryCommand(source, visitor.IncludeNestedSources);
            derived = inner;
            if (visitor.ColumnsProvider.HasAliases && !visitor.DontNeedAlias)
            {
                var resolvedIndex = derived is null
                    ? visitor.ColumnsProvider.FindAlias(source, null, false, visitor.IncludeNestedSources)
                    : index;
                if (resolvedIndex is not int aliasIndex
                    || (alias = visitor.AliasProvider?.FindAlias(aliasIndex)) is null)
                    return false;
            }
        }

        if (derived is not null)
            return TryRenderDeclaredDerivedColumn(visitor, derived, property, alias, out sql);

        var column = property.GetPropertyColumnName(visitor.Options, source);
        if (string.IsNullOrEmpty(column))
            return false;
        using var valueVisitor = visitor.Clone();
        if (alias is not null)
            valueVisitor.Builder!.Append(alias).Append('.');
        MemberTranslator.AppendColumn(valueVisitor, column,
            suppressCollation ? null : MemberTranslator.ResolveCollation(visitor, source, property));
        sql = valueVisitor.ToString();
        return true;
    }

    private static bool TryRenderRegex(BaseExpressionVisitor visitor, QueryAnalysis? analysis,
        IrOperation[] operations, IrOperation operation, out string sql, bool emit = true)
    {
        sql = "";
        if (operation.Symbol is not MethodInfo { DeclaringType: var owner } method
            || owner != typeof(Regex)
            || operation.CallOperands is not { } arguments
            || method.Name is not (nameof(Regex.IsMatch) or nameof(Regex.Replace))
            || !visitor.Dialect.SupportsRegex)
            return false;

        bool RenderInput(int operandIndex, out string fragment)
        {
            fragment = "";
            var operand = operations[operandIndex];
            if (!emit)
            {
                if (analysis is null)
                    return TryRenderDecodedString(visitor, operations, operand, false, out fragment);
                if (TryReadDecodedStringConstructor(operations, operandIndex, out _, out var countIndex))
                    return ValidateDecodedStringConstructorCount(visitor, analysis, operations, countIndex);
                return ValidateDecodedStringConstructorCount(visitor, analysis, operations, operandIndex);
            }
            return TryRenderDecodedString(visitor, operations, operand, false, out fragment)
                || (analysis is not null
                    && TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out fragment));
        }

        var replace = method.Name == nameof(Regex.Replace);
        if (operation.HasCallReceiver)
        {
            if (arguments.Length != (replace ? 3 : 2)
                || !TryDecodeRegexReceiver(visitor, analysis, operations, arguments[0], out var receiverPattern, out var receiverOptions)
                || operations[arguments[1]].ResultType != typeof(string))
                return false;
            string? receiverReplacement = null;
            if (replace)
            {
                if (operations[arguments[2]].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string replacementText })
                    return false;
                receiverReplacement = replacementText;
            }
            if (!RenderInput(arguments[1], out var input))
                return false;
            sql = RegexSqlTranslator.RenderDecoded(visitor, input, receiverPattern, receiverReplacement,
                RegexSqlTranslator.ResolveOptions(receiverOptions));
            return true;
        }

        var required = replace ? 3 : 2;
        if (arguments.Length < required || arguments.Length > required + 1
            || operations[arguments[1]].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string pattern })
            return false;

        string? replacement = null;
        if (replace)
        {
            if (operations[arguments[2]].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string text })
                return false;
            replacement = text;
        }
        var options = RegexOptions.None;
        if (arguments.Length > required)
        {
            if (operations[arguments[required]].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: RegexOptions flags })
                return false;
            options = flags;
        }
        if (operations[arguments[0]].ResultType != typeof(string)
            || !RenderInput(arguments[0], out var value))
            return false;

        sql = RegexSqlTranslator.RenderDecoded(visitor, value, pattern, replacement, RegexSqlTranslator.ResolveOptions(options));
        return true;
    }

    private static bool TryDecodeRegexReceiver(BaseExpressionVisitor visitor, QueryAnalysis? analysis,
        IrOperation[] operations, int receiverIndex, out string pattern, out RegexOptions options)
    {
        pattern = "";
        options = RegexOptions.None;
        var index = receiverIndex;
        var receiver = operations[index];
        while (receiver.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && receiver.OperatorMethod is null
            && receiver.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            index = child;
            receiver = operations[child];
        }
        if (receiver.Operand is { Kind: IrOperandKind.Literal, LiteralValue: Regex regex })
        {
            (pattern, options) = RegexSqlTranslator.DescribeRegex(regex);
            return true;
        }
        if (receiver.Operand is { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            && analysis is not null
            && (uint)slot < (uint)analysis.Captures.Length
            && typeof(Regex).IsAssignableFrom(analysis.Captures[slot].ValueType))
        {
            var values = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
            if (values.ReadSlot(analysis, slot, visitor.QueryProvider) is not Regex captured)
                return false;
            (pattern, options) = RegexSqlTranslator.DescribeRegex(captured);
            return true;
        }
        if (receiver.Symbol is not ConstructorInfo { DeclaringType: var owner } || owner != typeof(Regex)
            || receiver.ConstructorOperands is not { Length: 1 or 2 } args)
            return false;
        var literalPattern = IsDecodedRegexLiteral(operations, args[0]);
        if (!TryReadDecodedRegexValue(visitor, analysis, operations, args[0], out string text))
            return false;
        if (args.Length == 2)
        {
            if (literalPattern && !IsDecodedRegexLiteral(operations, args[1]))
                return false;
            if (!TryReadDecodedRegexValue(visitor, analysis, operations, args[1], out RegexOptions flags))
                return false;
            options = flags;
        }
        pattern = text;
        return true;
    }

    private static bool IsDecodedRegexLiteral(IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        return operation.Operand is { Kind: IrOperandKind.Literal };
    }

    private static bool TryReadDecodedRegexValue<T>(BaseExpressionVisitor visitor, QueryAnalysis? analysis,
        IrOperation[] operations, int operandIndex, out T value)
    {
        value = default!;
        var index = operandIndex;
        var operation = operations[index];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            index = child;
            operation = operations[child];
        }
        if (operation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: T literal })
        {
            value = literal;
            return true;
        }
        if (operation.Operand is { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            && analysis is not null
            && (uint)slot < (uint)analysis.Captures.Length
            && typeof(T).IsAssignableFrom(analysis.Captures[slot].ValueType))
        {
            var values = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
            if (values.ReadSlot(analysis, slot, visitor.QueryProvider) is T captured)
            {
                value = captured;
                return true;
            }
        }
        return false;
    }

    private static bool TryRenderScalarCall(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation operation, out string sql, QueryAnalysis? analysis = null, bool emit = true,
        bool allowDecodedProviderScalar = false)
    {
        sql = "";
        if (operation.Symbol is not MethodInfo method || operation.CallOperands is not { } arguments)
            return false;
        if (method.DeclaringType == typeof(SqlFunctions) && method.Name == nameof(SqlFunctions.Column))
            return TryRenderDecodedColumnMarker(visitor, operations, operation, out sql);
        if (TryRenderDecodedPivotMarker(visitor, operations, operation, out sql))
            return true;
        if (method.DeclaringType == typeof(SqlServerFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && (method.Name is nameof(SqlServerFunctions.xml_value)
                    or nameof(SqlServerFunctions.xml_query))
            && arguments.Length is 3 or 4)
            return TryRenderDecodedSqlServerXml(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if (method.DeclaringType == typeof(SqlServerFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && (method.Name is nameof(SqlServerFunctions.json_value)
                    or nameof(SqlServerFunctions.json_query)
                    or nameof(SqlServerFunctions.json_modify)
                    or nameof(SqlServerFunctions.isjson))
            && arguments.Length is 2 or 3 or 4)
            return TryRenderDecodedSqlServerTextJson(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if (method.DeclaringType == typeof(PostgresFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && (method.Name is nameof(PostgresFunctions.cardinality)
                    or nameof(PostgresFunctions.array_length)
                    or nameof(PostgresFunctions.array_ndims)
                    or nameof(PostgresFunctions.array_lower)
                    or nameof(PostgresFunctions.array_upper)
                    or nameof(PostgresFunctions.array_to_string)
                    or nameof(PostgresFunctions.array_position)
                    or nameof(PostgresFunctions.array_append)
                    or nameof(PostgresFunctions.array_prepend)
                    or nameof(PostgresFunctions.array_cat)
                    or nameof(PostgresFunctions.array_remove)
                    or nameof(PostgresFunctions.array_replace)
                    or nameof(PostgresFunctions.array_fill)
                    or nameof(PostgresFunctions.array_dims)
                    or nameof(PostgresFunctions.array_positions)
                    or nameof(PostgresFunctions.array_shuffle)
                    or nameof(PostgresFunctions.array_sample)
                    or nameof(PostgresFunctions.trim_array)
                    or nameof(PostgresFunctions.string_to_array))
            && arguments.Length is 2 or 3 or 4)
            return TryRenderDecodedPostgresArrayFunction(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(PostgresFunctions.json_get)
                or nameof(PostgresFunctions.json_get_text)
                or nameof(PostgresFunctions.json_get_path)
                or nameof(PostgresFunctions.json_get_path_text))
            && method.DeclaringType == typeof(PostgresFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && operation.CallOperands is [_, var jsonAccessDocument, var jsonAccessKey])
            return TryRenderDecodedPostgresJsonAccess(visitor, analysis, operations, method,
                jsonAccessDocument, jsonAccessKey, out sql, validateOnly: !emit);
        if ((method.Name is nameof(MySqlFunctions.date_format)
                or nameof(MySqlFunctions.time_format))
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 3)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(MySqlFunctions.dayname)
                or nameof(MySqlFunctions.monthname))
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if (method.Name == nameof(MySqlFunctions.inet_ntoa)
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(MySqlFunctions.statement_digest)
                or nameof(MySqlFunctions.statement_digest_text))
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if (method.Name == nameof(MySqlFunctions.substring_index)
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 4)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if (method.Name == nameof(MySqlFunctions.conv)
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 4)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(MySqlFunctions.bin)
                or nameof(MySqlFunctions.oct))
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if (method.Name == nameof(MySqlFunctions.make_set)
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 3)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if (method.Name == nameof(MySqlFunctions.export_set)
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length is 4 or 5 or 6)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if (method.Name == nameof(MySqlFunctions.format)
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 3)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(MySqlFunctions.quote)
                or nameof(MySqlFunctions.soundex)
                or nameof(MySqlFunctions.hex))
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(MySqlFunctions.json_quote)
                or nameof(MySqlFunctions.json_pretty)
                or nameof(MySqlFunctions.json_type)
                or nameof(MySqlFunctions.json_compact)
                or nameof(MySqlFunctions.json_detailed)
                or nameof(MySqlFunctions.json_loose))
            && method.DeclaringType == typeof(MySqlFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver)
            return TryRenderDecodedMySqlNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(SqliteFunctions.json_get_text)
                or nameof(SqliteFunctions.json_get)
                or nameof(SqliteFunctions.json_type)
                or nameof(SqliteFunctions.json_pretty)
                or nameof(SqliteFunctions.json_quote)
                or nameof(SqliteFunctions.json_extract))
            && method.DeclaringType == typeof(SqliteFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length >= 2)
            return TryRenderDecodedSqliteNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if (method.Name == nameof(SqliteFunctions.timediff)
            && method.DeclaringType == typeof(SqliteFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 3)
            return TryRenderDecodedSqliteNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(SqliteFunctions.@typeof)
                or nameof(SqliteFunctions.unicode)
                or nameof(SqliteFunctions.octet_length))
            && method.DeclaringType == typeof(SqliteFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedSqliteNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(SqliteFunctions.json)
                or nameof(SqliteFunctions.json_patch)
                or nameof(SqliteFunctions.json_group_array)
                or nameof(SqliteFunctions.json_group_object))
            && method.DeclaringType == typeof(SqliteFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length is 2 or 3)
            return TryRenderDecodedSqliteNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(SqliteFunctions.hex)
                or nameof(SqliteFunctions.quote)
                or nameof(SqliteFunctions.soundex))
            && method.DeclaringType == typeof(SqliteFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedSqliteNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(SqliteFunctions.printf)
                or nameof(SqliteFunctions.format)
                or nameof(SqliteFunctions.@char)
                or nameof(SqliteFunctions.json_array)
                or nameof(SqliteFunctions.json_object)
                or nameof(SqliteFunctions.json_array_insert)
                or nameof(SqliteFunctions.json_insert)
                or nameof(SqliteFunctions.json_replace)
                or nameof(SqliteFunctions.json_set)
                or nameof(SqliteFunctions.json_remove))
            && method.DeclaringType == typeof(SqliteFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length >= 2)
            return TryRenderDecodedSqliteNativeScalar(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(ClickHouseFunctions.json_all_paths)
                or nameof(ClickHouseFunctions.json_all_paths_with_types)
                or nameof(ClickHouseFunctions.to_json_string)
                or nameof(ClickHouseFunctions.json_dynamic_paths)
                or nameof(ClickHouseFunctions.json_dynamic_paths_with_types)
                or nameof(ClickHouseFunctions.json_shared_data_paths)
                or nameof(ClickHouseFunctions.json_shared_data_paths_with_types))
            && method.DeclaringType == typeof(ClickHouseFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedClickHouseNativeJson(visitor, analysis, operations, method,
                arguments[1], out sql, validateOnly: !emit);
        if ((method.Name is nameof(ClickHouseFunctions.json_value)
                or nameof(ClickHouseFunctions.json_query))
            && method.DeclaringType == typeof(ClickHouseFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 3)
            return TryRenderDecodedClickHouseJsonExtractPath(visitor, analysis, operations, method,
                arguments[1], arguments[2], out sql, validateOnly: !emit);
        if ((method.Name is nameof(ClickHouseFunctions.length)
                or nameof(ClickHouseFunctions.has)
                or nameof(ClickHouseFunctions.index_of)
                or nameof(ClickHouseFunctions.has_any)
                or nameof(ClickHouseFunctions.has_all)
                or nameof(ClickHouseFunctions.starts_with)
                or nameof(ClickHouseFunctions.ends_with)
                or nameof(ClickHouseFunctions.has_substr)
                or nameof(ClickHouseFunctions.array_distinct)
                or nameof(ClickHouseFunctions.array_avg)
                or nameof(ClickHouseFunctions.array_sum)
                or nameof(ClickHouseFunctions.array_min)
                or nameof(ClickHouseFunctions.array_max)
                or nameof(ClickHouseFunctions.array_product)
                or nameof(ClickHouseFunctions.count_equal)
                or nameof(ClickHouseFunctions.array_sort)
                or nameof(ClickHouseFunctions.array_reverse)
                or nameof(ClickHouseFunctions.array_join)
                or nameof(ClickHouseFunctions.array_string_concat)
                or nameof(ClickHouseFunctions.split_by_char)
                or nameof(ClickHouseFunctions.range)
                or nameof(ClickHouseFunctions.array_enumerate)
                or nameof(ClickHouseFunctions.array_cum_sum)
                or nameof(ClickHouseFunctions.array_slice)
                or nameof(ClickHouseFunctions.array_push_back)
                or nameof(ClickHouseFunctions.array_element)
                or nameof(ClickHouseFunctions.array_enumerate_dense)
                or nameof(ClickHouseFunctions.array_zip)
                or nameof(ClickHouseFunctions.array_difference)
                or nameof(ClickHouseFunctions.array_compact)
                or nameof(ClickHouseFunctions.array_pop_back)
                or nameof(ClickHouseFunctions.array_pop_front)
                or nameof(ClickHouseFunctions.array_push_front)
                or nameof(ClickHouseFunctions.array_resize)
                or nameof(ClickHouseFunctions.array_rotate_left)
                or nameof(ClickHouseFunctions.array_rotate_right)
                or nameof(ClickHouseFunctions.array_reverse_sort)
                or nameof(ClickHouseFunctions.array_shingles)
                or nameof(ClickHouseFunctions.array_with_constant)
                or nameof(ClickHouseFunctions.array_jaccard_index)
                or nameof(ClickHouseFunctions.array_similarity)
                or nameof(ClickHouseFunctions.array_shift_left)
                or nameof(ClickHouseFunctions.array_shift_right)
                or nameof(ClickHouseFunctions.array_random_sample)
                or nameof(ClickHouseFunctions.array_partial_sort)
                or nameof(ClickHouseFunctions.array_remove)
                or nameof(ClickHouseFunctions.array_top_k)
                or nameof(ClickHouseFunctions.array_bottom_k)
                or nameof(ClickHouseFunctions.array_transpose)
                or nameof(ClickHouseFunctions.array_cum_sum_non_negative))
            && method.DeclaringType == typeof(ClickHouseFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length is >= 2 and <= 5)
            return TryRenderDecodedClickHouseArrayFunction(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit, emit: emit);
        if ((method.Name is nameof(ClickHouseFunctions.region_to_name)
                or nameof(ClickHouseFunctions.region_to_city)
                or nameof(ClickHouseFunctions.region_to_area)
                or nameof(ClickHouseFunctions.region_to_district)
                or nameof(ClickHouseFunctions.region_to_country)
                or nameof(ClickHouseFunctions.region_to_continent)
                or nameof(ClickHouseFunctions.region_to_top_continent)
                or nameof(ClickHouseFunctions.region_to_population)
                or nameof(ClickHouseFunctions.region_hierarchy)
                or nameof(ClickHouseFunctions.region_in))
            && method.DeclaringType == typeof(ClickHouseFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length is >= 2 and <= 4)
            return TryRenderDecodedClickHouseRegion(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(ClickHouseFunctions.dict_get)
                or nameof(ClickHouseFunctions.dict_get_or_default)
                or nameof(ClickHouseFunctions.dict_get_or_null)
                or nameof(ClickHouseFunctions.dict_get_all)
                or nameof(ClickHouseFunctions.dict_get_descendants)
                or nameof(ClickHouseFunctions.dict_has)
                or nameof(ClickHouseFunctions.dict_get_hierarchy)
                or nameof(ClickHouseFunctions.dict_get_children)
                or nameof(ClickHouseFunctions.dict_is_in))
            && method.DeclaringType == typeof(ClickHouseFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length is >= 3 and <= 5)
            return TryRenderDecodedClickHouseDictionary(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(ClickHouseFunctions.json_key)
                or nameof(ClickHouseFunctions.json_merge_patch)
                or nameof(ClickHouseFunctions.json_extract_keys)
                or nameof(ClickHouseFunctions.json_extract_array_raw)
                or nameof(ClickHouseFunctions.json_extract_keys_and_values)
                or nameof(ClickHouseFunctions.json_extract_keys_and_values_raw))
            && method.DeclaringType == typeof(ClickHouseFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length is >= 2 and <= 4)
            return TryRenderDecodedClickHouseJsonExtractArgs(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(ClickHouseFunctions.is_valid_json)
                or nameof(ClickHouseFunctions.json_array_length))
            && method.DeclaringType == typeof(ClickHouseFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedClickHouseJsonExtractCheck(visitor, analysis, operations, method,
                arguments[1], out sql, validateOnly: !emit);
        if ((method.Name is nameof(ClickHouseFunctions.json_extract_string)
                or nameof(ClickHouseFunctions.json_extract_raw)
                or nameof(ClickHouseFunctions.json_type)
                or nameof(ClickHouseFunctions.visit_param_extract_string)
                or nameof(ClickHouseFunctions.visit_param_extract_raw)
                or nameof(ClickHouseFunctions.simple_json_extract_string)
                or nameof(ClickHouseFunctions.simple_json_extract_raw))
            && method.DeclaringType == typeof(ClickHouseFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 3)
            return TryRenderDecodedClickHouseJsonExtractPlain(visitor, analysis, operations, method,
                arguments[1], arguments[2], out sql, validateOnly: !emit);
        if (method.Name == nameof(PostgresFunctions.array_to_json)
            && method.DeclaringType == typeof(PostgresFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedPostgresArrayToJson(visitor, analysis, operations, method,
                arguments[1], out sql, validateOnly: !emit);
        if (method.Name == nameof(PostgresFunctions.jsonb_set_lax)
            && method.DeclaringType == typeof(PostgresFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && method.GetParameters().Length == 5
            && arguments.Length == 6)
            return TryRenderDecodedPostgresJsonbSetLax(visitor, analysis, operations, method,
                arguments[1], arguments[2], arguments[3], arguments[4], arguments[5], out sql, validateOnly: !emit);
        if ((method.Name is nameof(PostgresFunctions.jsonb_set) or nameof(PostgresFunctions.jsonb_insert))
            && method.DeclaringType == typeof(PostgresFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && method.GetParameters().Length is 3 or 4
            && arguments.Length is 4 or 5)
            return TryRenderDecodedPostgresJsonbSetInsert(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if ((method.Name is nameof(PostgresFunctions.json_build_array)
                or nameof(PostgresFunctions.jsonb_build_array)
                or nameof(PostgresFunctions.json_build_object)
                or nameof(PostgresFunctions.jsonb_build_object)
                or nameof(PostgresFunctions.json_array)
                or nameof(PostgresFunctions.jsonb_array))
            && method.DeclaringType == typeof(PostgresFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedPostgresJsonArrayBuilder(visitor, analysis, operations, method,
                arguments[1], out sql, validateOnly: !emit);
        if ((method.Name is nameof(PostgresFunctions.jsonb_path_exists_tz)
                or nameof(PostgresFunctions.jsonb_path_match_tz)
                or nameof(PostgresFunctions.jsonb_path_query_array_tz)
                or nameof(PostgresFunctions.jsonb_path_query_first_tz))
            && method.DeclaringType == typeof(PostgresFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 5)
            return TryRenderDecodedPostgresJsonPathTz(visitor, analysis, operations, method,
                arguments[1], arguments[2], arguments[3], arguments[4], out sql, validateOnly: !emit);
        if ((method.Name is nameof(PostgresFunctions.json_contains)
                or nameof(PostgresFunctions.json_exists)
                or nameof(PostgresFunctions.jsonb_delete)
                or nameof(PostgresFunctions.json_concat))
            && method.DeclaringType == typeof(PostgresFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 3)
            return TryRenderDecodedPostgresJsonOperator(visitor, analysis, operations, method,
                arguments[1], arguments[2], out sql, validateOnly: !emit);
        if ((method.Name is nameof(PostgresFunctions.to_json)
                or nameof(PostgresFunctions.to_jsonb)
                or nameof(PostgresFunctions.json_array_length)
                or nameof(PostgresFunctions.jsonb_array_length)
                or nameof(PostgresFunctions.json_typeof)
                or nameof(PostgresFunctions.jsonb_typeof)
                or nameof(PostgresFunctions.jsonb_strip_nulls)
                or nameof(PostgresFunctions.jsonb_pretty)
                or nameof(PostgresFunctions.json_scalar)
                or nameof(PostgresFunctions.row_to_json)
                or nameof(PostgresFunctions.json_cast)
                or nameof(PostgresFunctions.json)
                or nameof(PostgresFunctions.json_serialize)
                or nameof(PostgresFunctions.jsonpath))
            && method.DeclaringType == typeof(PostgresFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 2)
            return TryRenderDecodedPostgresJsonScalarFunction(visitor, analysis, operations, method,
                arguments[1], out sql, validateOnly: !emit);
        if ((method.Name is nameof(PostgresFunctions.jsonb_path_query_first)
                or nameof(PostgresFunctions.jsonb_path_query_array)
                or nameof(PostgresFunctions.json_value)
                or nameof(PostgresFunctions.json_query))
            && method.DeclaringType == typeof(PostgresFunctions) && !method.IsStatic
            && analysis is not null && operation.HasCallReceiver
            && arguments.Length == 3)
            return TryRenderDecodedPostgresJsonPathFunction(visitor, analysis, operations, method,
                arguments[1], arguments[2], out sql, validateOnly: !emit);
        if (method.DeclaringType == typeof(SqlFunctions) && method.IsStatic
            && method.Name is nameof(SqlFunctions.VectorDistance) or nameof(SqlFunctions.VectorSearchDistance)
            && analysis is not null)
        {
            if (emit)
                return TryRenderDecodedVectorDistanceMarker(visitor, analysis, operations, method, arguments, out sql);
            using var validation = visitor.Clone();
            return TryRenderDecodedVectorDistanceMarker(validation, analysis, operations, method, arguments, out sql);
        }
        if (method.Name == nameof(PostgresFunctions.array_element)
            && (method.DeclaringType == typeof(PostgresFunctions) || method.DeclaringType == typeof(PostgresArrayElementExtensions))
            && analysis is not null
            && arguments.Length is >= 3 and <= 8
            && (method.IsStatic ? !operation.HasCallReceiver : operation.HasCallReceiver))
            return TryRenderDecodedPostgresArrayElement(visitor, analysis, operations, method,
                arguments, out sql, validateOnly: !emit);
        if (allowDecodedProviderScalar
            && (method.DeclaringType == typeof(PostgresFunctions) || method.DeclaringType == typeof(CommonFunctions)
                || method.DeclaringType == typeof(MySqlFunctions) || method.DeclaringType == typeof(ClickHouseFunctions)
                || method.DeclaringType == typeof(SqliteFunctions) || method.DeclaringType == typeof(SqlServerFunctions))
            && !method.IsStatic && analysis is not null && operation.HasCallReceiver
            && TryRenderDecodedProviderScalarCall(visitor, analysis, operations, method, arguments, out sql,
                validateOnly: !emit, requireBatchedScalarCatalog: true))
            return true;
        if (operation.HasCallReceiver)
        {
            if (method.DeclaringType == typeof(string))
                return TryRenderSimpleStringCall(visitor, analysis, operations, method.Name, arguments, out sql);

            var offset = method.DeclaringType == typeof(DateTimeOffset);
            if ((!offset && method.DeclaringType != typeof(DateTime))
                || arguments.Length != 2 || DateTimeFunctionTranslator.ResolveField(method.Name) is not { } field
                || !(offset ? visitor.Dialect.SupportsDateTimeOffsetTranslation : visitor.Dialect.SupportsDateArithmetic))
                return false;
            bool RenderArgument(int index, out string fragment)
                => analysis is not null
                    ? TryRenderDecodedStringConstructorCount(visitor, analysis, operations, arguments[index], out fragment, emit)
                    : TryRenderPureOperand(visitor, operations, operations[arguments[index]], out fragment);
            if (!RenderArgument(0, out var date) || !RenderArgument(1, out var amount))
                return false;
            sql = DateTimeFunctionTranslator.RenderDateAdd(visitor, field, date, amount, offset);
            return true;
        }
        if (method.IsStatic && arguments.Length == 2
            && ScalarFunctionTranslator.ResolveSpatialMethod(method) is not null)
            return TryRenderDecodedSpatialCall(visitor, analysis, operations, operation, emit: true, out sql);
        var math = method.DeclaringType == typeof(Math);
        var mathName = math ? MathFunctionTranslator.ResolveName(method.Name, arguments.Length) : null;
        var concat = method.DeclaringType == typeof(string) && method.IsStatic && method.Name == nameof(string.Concat)
            && arguments.Length >= 2;
        var convert = method.DeclaringType == typeof(Convert) && method.IsStatic && arguments.Length == 1
            && TypeFacts.TryGetNumericConversion(operations[arguments[0]].ResultType, method.ReturnType, out _);
        var attribute = math || concat || convert ? null : ScalarFunctionTranslator.ResolveSqlFunctionAttribute(method);
        if (math ? mathName is null : !concat && !convert
            && (attribute is null || !ScalarFunctionTranslator.CanDispatchDecodedAttribute(method)))
            return false;

        // Render only side-effect-free operands before publishing the fragment. If any
        // operand needs the legacy path, no parameter or text has escaped this attempt.
        var parts = new string[arguments.Length];
        var types = math ? new Type[arguments.Length] : null;
        for (var i = 0; i < arguments.Length; i++)
        {
            var operandIndex = arguments[i];
            var operand = operations[operandIndex];
            if (concat && operand.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                && operand.ResultType == typeof(object) && operand.OperatorMethod is null
                && operand.ChildIndex is int unboxed)
            {
                operandIndex = unboxed;
                operand = operations[unboxed];
            }
            if (types is not null)
                types[i] = operand.ResultType;
            if (analysis is not null)
            {
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out parts[i], emit))
                    return false;
            }
            else if (!TryRenderPureOperand(visitor, operations, operand, out parts[i]))
                return false;
        }

        if (mathName is not null)
        {
            sql = visitor.Dialect.MakeMathFunction(mathName, parts, types!);
            return true;
        }
        if (concat)
        {
            sql = ScalarFunctionTranslator.RenderConcat(visitor, parts);
            return true;
        }
        if (convert && TypeFacts.TryGetNumericConversion(operations[arguments[0]].ResultType, method.ReturnType, out var target))
        {
            sql = visitor.Kw("cast(") + parts[0] + visitor.Kw(" as ") + visitor.Dialect.MakeTypeName(target) + ")";
            return true;
        }

        using var functionVisitor = visitor.Clone();
        ScalarFunctionTranslator.BeginAttributedCall(functionVisitor, method, attribute!);
        functionVisitor.Builder!.AppendJoin(", ", parts).Append(')');
        sql = functionVisitor.ToString();
        return true;
    }

    private static bool TryRenderDecodedSpatialCall(BaseExpressionVisitor visitor, QueryAnalysis? analysis,
        IrOperation[] operations, IrOperation operation, bool emit, out string sql)
    {
        sql = "";
        if (operation.Symbol is not MethodInfo { IsStatic: true } method
            || operation.CallOperands is not { Length: 2 } arguments
            || ScalarFunctionTranslator.ResolveSpatialMethod(method) is not { } spatial)
            return false;
        if (visitor.Dialect is not SqlDialectBase { SupportsSqlServerSpatial: true })
            return false;
        var parameters = method.GetParameters();
        var receiver = operations[arguments[0]];
        var argument = operations[arguments[1]];
        if (receiver.ResultType != parameters[0].ParameterType || argument.ResultType != parameters[1].ParameterType)
            return false;
        if (!emit)
            return IsDecodedSpatialOperandShape(receiver) && IsDecodedSpatialOperandShape(argument);
        bool RenderSpatialOperand(IrOperation operand, int operandIndex, Type parameterType, out string fragment)
        {
            if (analysis is not null
                && TryRenderDecodedMapLambdaBody(visitor, analysis, operations, operandIndex, out fragment, emit))
                return true;
            return TryRenderDecodedString(visitor, operations, operand, false, out fragment, parameterType)
                || TryRenderPureOperand(visitor, operations, operand, out fragment);
        }
        if (!RenderSpatialOperand(receiver, arguments[0], parameters[0].ParameterType, out var left)
            || !RenderSpatialOperand(argument, arguments[1], parameters[1].ParameterType, out var right))
            return false;
        sql = ScalarFunctionTranslator.RenderSpatialMethod(spatial, left, right);
        return true;
    }

    private static bool IsDecodedSpatialOperandShape(IrOperation operand)
        => operand.Operand.Kind is IrOperandKind.Column or IrOperandKind.CaptureSlot or IrOperandKind.Literal
            or IrOperandKind.PositionalParameter;

    private static bool TryRenderDecodedColumnMarker(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation operation, out string sql)
    {
        sql = "";
        if (operation.Symbol is not MethodInfo { IsStatic: true, DeclaringType: var owner, Name: nameof(SqlFunctions.Column) } method
            || owner != typeof(SqlFunctions) || operation.HasCallReceiver || operation.CallOperands is not [_, var argument]
            || operations[argument].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string columnName }
            || !TryResolveDecodedColumnMarkerAlias(visitor, operations, operation.CallOperands[0], out var alias))
            return false;
        using var renderer = visitor.Clone();
        if (alias is not null)
            renderer.Builder!.Append(alias).Append('.');
        renderer.AppendAlwaysQuotedIdentifier(columnName);
        sql = renderer.ToString();
        visitor.ColumnName = columnName;
        return true;
    }

    private static bool TryRenderDecodedPivotMarker(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation operation, out string sql)
    {
        sql = "";
        if (operation.Symbol is not MethodInfo { IsGenericMethod: true, DeclaringType: var declaring } method)
            return false;
        var definition = method.GetGenericMethodDefinition();
        string marker;
        if (declaring == typeof(PivotValues) && definition.Name == nameof(PivotValues.Value))
            marker = nameof(PivotValues);
        else if (declaring == typeof(UnpivotValues)
            && definition.Name is nameof(UnpivotValues.Value) or nameof(UnpivotValues.Name))
            marker = nameof(UnpivotValues);
        else
            return false;
        if (!operation.HasCallReceiver || operation.CallOperands is not [_, var argument]
            || operations[argument] is not
            {
                NodeType: ExpressionType.Constant,
                Operand: { Kind: IrOperandKind.Literal, LiteralValue: string columnName }
            }
            || string.IsNullOrEmpty(columnName))
            throw new BuildSqlCommandException(
                $"The {marker} marker requires a compile-time constant column name.");
        var index = visitor.ColumnsProvider.FindAlias(typeof(TableAlias), null, false)
            ?? throw new BuildSqlCommandException(
                $"The {marker} marker requires a bound PIVOT/UNPIVOT result source; no TableAlias source is in scope, " +
                $"so the column '{columnName}' cannot be resolved.");
        if (visitor.ColumnsProvider.FindAlias(typeof(TableAlias), 1, false) is not null)
            throw new BuildSqlCommandException(
                $"The {marker} marker matches more than one TableAlias source in scope, so the column '{columnName}' " +
                $"is ambiguous: the marker does not name its PIVOT/UNPIVOT result source. Reference the intended " +
                $"source explicitly with SqlFunctions.Column<T>(source, \"{columnName}\").");
        using var renderer = visitor.Clone();
        if (!visitor.DontNeedAlias && visitor.ColumnsProvider.HasAliases && visitor.AliasProvider is { } aliases)
            renderer.Builder!.Append(aliases.FindAlias(index)).Append('.');
        renderer.AppendAlwaysQuotedIdentifier(columnName);
        sql = renderer.ToString();
        visitor.ColumnName = columnName;
        return true;
    }

    private static bool TryResolveDecodedColumnMarkerAlias(BaseExpressionVisitor visitor, IrOperation[] operations,
        int sourceIndex, out string? alias)
    {
        alias = null;
        var index = sourceIndex;
        while (operations[index].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operations[index].ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            index = child;
        var source = operations[index];
        var needsAlias = visitor.ColumnsProvider.HasAliases && !visitor.DontNeedAlias;
        if (source.Operand.Kind == IrOperandKind.EntitySource)
        {
            var sourceType = source.Operand.SourceType ?? source.ResultType;
            if (!needsAlias || sourceType.IsAssignableTo(typeof(IProjection)))
                return true;
            if (visitor.ColumnsProvider.FindAlias(sourceType, 1, false, visitor.IncludeNestedSources) is not null)
                return false;
            if (visitor.ColumnsProvider.FindAlias(sourceType, null, false, visitor.IncludeNestedSources) is int sourceAlias)
                alias = visitor.AliasProvider?.FindAlias(sourceAlias);
            return true;
        }
        if (source.NodeType == ExpressionType.MemberAccess
            && source.Operand is { Kind: IrOperandKind.Column, SourceType: { } projectionType, Member: { } member }
            && projectionType.IsAssignableTo(typeof(IProjection)))
        {
            if (!needsAlias)
                return true;
            var position = ProjectionAliasCache.GetMemberPosition(member);
            var occurrence = ProjectionAliasCache.GetOccurrence(projectionType, position);
            if (visitor.ColumnsProvider.FindAlias(source.ResultType, occurrence, false, visitor.IncludeNestedSources) is not int sourceAlias)
                return false;
            alias = visitor.AliasProvider?.FindAlias(sourceAlias);
            return true;
        }
        return false;
    }

    private static bool TryRenderSimpleStringCall(BaseExpressionVisitor visitor, QueryAnalysis? analysis,
        IrOperation[] operations, string method, int[] arguments, out string sql)
    {
        sql = "";
        bool RenderArgument(int index, out string fragment)
            => analysis is not null
                ? TryRenderDecodedStringConstructorCount(visitor, analysis, operations, arguments[index], out fragment)
                : TryRenderPureOperand(visitor, operations, operations[arguments[index]], out fragment);
        if (method is nameof(string.ToUpper) or nameof(string.ToLower) && arguments.Length == 2
            && operations[arguments[1]].Symbol is PropertyInfo
                { DeclaringType: var cultureType, Name: nameof(CultureInfo.InvariantCulture) }
            && cultureType == typeof(CultureInfo)
            && RenderArgument(0, out var cultureReceiver))
        {
            sql = method == nameof(string.ToUpper) ? visitor.Dialect.MakeUpper(cultureReceiver)
                : visitor.Dialect.MakeLower(cultureReceiver);
            return true;
        }
        if (method is nameof(string.IndexOf) or nameof(string.LastIndexOf))
            return TryRenderStringSearch(visitor, analysis, operations, arguments, method == nameof(string.LastIndexOf), out sql);
        if (method is nameof(string.PadLeft) or nameof(string.PadRight))
        {
            if (arguments.Length is not (2 or 3) || operations[arguments[1]].ResultType != typeof(int))
                return false;
            var padding = ' ';
            if (arguments.Length == 3)
            {
                if (operations[arguments[2]].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: char ch })
                    return false;
                padding = ch;
            }
            if (!RenderArgument(0, out var value) || !RenderArgument(1, out var width))
                return false;
            sql = visitor.Dialect.MakePad(value, width, visitor.RenderStringLiteral(padding.ToString()), method == nameof(string.PadLeft));
            return true;
        }
        var supported = method switch
        {
            nameof(string.ToUpper) or nameof(string.ToUpperInvariant) or nameof(string.ToLower)
                or nameof(string.ToLowerInvariant) or nameof(string.Trim) or nameof(string.TrimStart)
                or nameof(string.TrimEnd) => arguments.Length == 1,
            nameof(string.Substring) or nameof(string.Remove) => arguments.Length is 2 or 3
                && operations[arguments[1]].ResultType == typeof(int)
                && (arguments.Length == 2 || operations[arguments[2]].ResultType == typeof(int)),
            nameof(string.Replace) => arguments.Length == 3 && operations[arguments[1]].ResultType == typeof(string)
                && operations[arguments[2]].ResultType == typeof(string),
            nameof(string.Insert) => arguments.Length == 3 && operations[arguments[1]].ResultType == typeof(int)
                && operations[arguments[2]].ResultType == typeof(string),
            _ => false,
        };
        if (!supported || !RenderArgument(0, out var receiver))
            return false;
        string? first = null;
        string? second = null;
        if (arguments.Length > 1 && !RenderArgument(1, out first))
            return false;
        if (arguments.Length > 2 && !RenderArgument(2, out second))
            return false;
        sql = StringFunctionTranslator.RenderSimpleInstance(visitor, method, receiver, first, second);
        return true;
    }

    private static bool TryRenderStringSearch(BaseExpressionVisitor visitor, QueryAnalysis? analysis,
        IrOperation[] operations, int[] arguments, bool last, out string sql)
    {
        sql = "";
        if (arguments.Length < 2 || arguments.Length > (last ? 3 : 4)
            || operations[arguments[1]].ResultType != typeof(string))
            return false;
        var start = -1;
        StringComparison? comparison = null;
        for (var i = 2; i < arguments.Length; i++)
        {
            var argument = operations[arguments[i]];
            if (!last && start < 0 && comparison is null && argument.ResultType == typeof(int))
                start = arguments[i];
            else if (comparison is null && visitor.Dialect.SupportsOrdinalComparison
                && argument.Operand is { Kind: IrOperandKind.Literal, LiteralValue: StringComparison mode }
                && mode is StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase)
                comparison = mode;
            else
                return false;
        }
        if (!Render(arguments[0], out var value) || !Render(arguments[1], out var substring))
            return false;
        string? startSql = null;
        if (start >= 0)
        {
            if (!Render(start, out var startValue))
                return false;
            startSql = startValue;
        }
        sql = StringFunctionTranslator.RenderSearch(visitor, value, substring, startSql,
            last, comparison is not null, comparison == StringComparison.OrdinalIgnoreCase);
        return true;

        bool Render(int operationIndex, out string fragment)
        {
            var argument = operations[operationIndex];
            var previous = visitor.SuppressColumnCollation;
            if (comparison is not null)
                visitor.SuppressColumnCollation = true;
            try
            {
                if (comparison is not null && argument.Operand.Kind == IrOperandKind.Column)
                    return TryRenderDecodedString(visitor, operations, argument, true, out fragment);
                if (analysis is not null)
                    return TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operationIndex, out fragment);
                if (comparison is null || argument.Operand.Kind == IrOperandKind.Literal)
                    return TryRenderPureOperand(visitor, operations, argument, out fragment);
                fragment = "";
                return false;
            }
            finally
            {
                visitor.SuppressColumnCollation = previous;
            }
        }
    }

    private static bool TryRenderStringNullOrEmpty(BaseExpressionVisitor visitor, QueryAnalysis? analysis,
        IrOperation[] operations, IrOperation call, out string sql, bool emit = true)
    {
        sql = "";
        if (call.Symbol is not MethodInfo { DeclaringType: var type, IsStatic: true, Name: nameof(string.IsNullOrEmpty) }
            || type != typeof(string) || call.CallOperands is not [var argument])
            return false;
        if (analysis is not null)
        {
            if (!emit)
            {
                if (TryReadDecodedStringConstructor(operations, argument, out _, out var countIndex))
                    return ValidateDecodedStringConstructorCount(visitor, analysis, operations, countIndex);
                return ValidateDecodedStringConstructorCount(visitor, analysis, operations, argument);
            }
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, argument, out var rendered))
                return false;
            sql = StringFunctionTranslator.RenderIsNullOrEmpty(visitor, rendered);
            return true;
        }
        if (!TryRenderPureOperand(visitor, operations, operations[argument], out var value))
            return false;
        sql = StringFunctionTranslator.RenderIsNullOrEmpty(visitor, value);
        return true;
    }

    private static bool TryRenderPureOperand(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation operand, out string sql)
    {
        if (operand.Operand is { Kind: IrOperandKind.LambdaParameter, LambdaParameterName: { } lambdaParameterName })
        {
            sql = lambdaParameterName;
            return true;
        }
        if (operand.NodeType == ExpressionType.Call
            && (TryRenderDecodedFormat(visitor, operations, operand, out sql)
                || TryRenderFormattedToString(visitor, operations, operand, out sql)))
            return true;
        if (TryRenderScalarMember(visitor, operations, operand, out sql))
            return true;
        if (operand.NodeType is ExpressionType.Coalesce or ExpressionType.Not or ExpressionType.OnesComplement
            && TryRenderPureOperator(visitor, operations, operand, out sql))
            return true;

        if (TryRenderInlineTupleElement(visitor, operations, operand, out sql))
            return true;
        if (TypeFacts.IsTupleLike(operand.ResultType) && TryRenderTuple(visitor, operations, operand, out sql))
            return true;
        if (operand.Operand is { Kind: IrOperandKind.Literal, ValueType: { } type, LiteralValue: var literal }
            && type != typeof(TimeSpan))
        {
            using var renderer = visitor.Clone();
            var emitted = renderer.TryEmitValue(type, literal);
            sql = renderer.ToString();
            return emitted;
        }

        var admitted = operand.ResultType == typeof(DateTimeOffset) && visitor.Dialect.SupportsDateTimeOffsetTranslation
            ? operand.ResultType
            : Nullable.GetUnderlyingType(operand.ResultType) is { } underlying
            && (underlying == typeof(int) || TypeFacts.TryGetNumericConversion(typeof(int), underlying, out _))
            ? operand.ResultType : null;
        return TryRenderDecodedString(visitor, operations, operand, false, out sql, admitted);
    }

    private static bool IsScalarMember(PropertyInfo property)
        => property.DeclaringType == typeof(string) && property.Name == nameof(string.Length)
            || (property.DeclaringType == typeof(DateTime) || property.DeclaringType == typeof(DateTimeOffset))
                && (MemberTranslator.ResolveDatePart(property.Name) is not null
                    || property.Name is nameof(DateTime.Now) or nameof(DateTime.UtcNow));

    private static bool TryRenderScalarMember(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation operation, out string sql, QueryAnalysis? analysis = null, bool emit = true)
    {
        sql = "";
        if (operation.NodeType != ExpressionType.MemberAccess
            || operation.Symbol is not PropertyInfo property || !IsScalarMember(property))
            return false;
        if (operation.Operand.Kind == IrOperandKind.StaticMember && property.GetMethod?.IsStatic == true)
        {
            if (property.Name is not (nameof(DateTime.Now) or nameof(DateTime.UtcNow)))
                return false;
            var utc = property.Name == nameof(DateTime.UtcNow);
            if (property.DeclaringType == typeof(DateTimeOffset))
            {
                if (!visitor.Dialect.SupportsDateTimeOffsetTranslation)
                    return false;
                sql = visitor.Dialect.MakeDateTimeOffsetNow(utc);
                return true;
            }
            if (property.DeclaringType != typeof(DateTime))
                return false;
            sql = visitor.Dialect.MakeNow(utc);
            return true;
        }
        if (operation.ChildIndex is not int receiver)
            return false;
        var source = operations[receiver];
        bool RenderReceiver(out string fragment)
        {
            if (analysis is null)
                return TryRenderPureOperand(visitor, operations, source, out fragment);
            if (emit)
                return TryRenderDecodedStringConstructorCount(visitor, analysis, operations, receiver, out fragment);
            if (TryReadDecodedStringConstructor(operations, receiver, out _, out var countIndex))
            {
                fragment = "";
                return ValidateDecodedStringConstructorCount(visitor, analysis, operations, countIndex);
            }
            if (TryValidateDecodedScalarMemberDateTimeReceiver(visitor, analysis, operations, receiver))
            {
                fragment = "";
                return true;
            }
            if (TryValidateDecodedScalarMemberStringCallReceiver(visitor, analysis, operations, receiver))
            {
                fragment = "";
                return true;
            }
            return TryRenderDecodedMapLambdaBody(visitor, analysis, operations, receiver, out fragment, emit);
        }
        if (property.DeclaringType == typeof(DateTimeOffset))
        {
            if (!visitor.Dialect.SupportsDateTimeOffsetTranslation
                || !RenderReceiver(out var offset))
                return false;
            sql = visitor.Dialect.MakeDatePart(MemberTranslator.ResolveDatePart(property.Name)!, offset, true);
            return true;
        }
        if (!RenderReceiver(out var value))
            return false;
        sql = property.DeclaringType == typeof(string)
            ? visitor.Dialect.MakeStringLength(value)
            : visitor.Dialect.MakeDatePart(MemberTranslator.ResolveDatePart(property.Name)!, value);
        return true;
    }

    private static bool TryValidateDecodedScalarMemberDateTimeReceiver(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, int receiverIndex)
    {
        var call = operations[receiverIndex];
        if (call.NodeType != ExpressionType.Call || call.Symbol is not MethodInfo method
            || !call.HasCallReceiver || call.CallOperands is not [var dateIndex, var amountIndex])
            return false;
        var offset = method.DeclaringType == typeof(DateTimeOffset);
        if ((!offset && method.DeclaringType != typeof(DateTime))
            || DateTimeFunctionTranslator.ResolveField(method.Name) is null
            || !(offset ? visitor.Dialect.SupportsDateTimeOffsetTranslation : visitor.Dialect.SupportsDateArithmetic))
            return false;
        return ValidateDecodedScalarMemberOperandNoRead(visitor, analysis, operations, dateIndex)
            && ValidateDecodedScalarMemberOperandNoRead(visitor, analysis, operations, amountIndex);
    }

    private static bool ValidateDecodedScalarMemberOperandNoRead(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, int operandIndex)
    {
        if (TryValidateDecodedScalarMemberDateTimeReceiver(visitor, analysis, operations, operandIndex)
            || TryValidateDecodedScalarMemberStringCallReceiver(visitor, analysis, operations, operandIndex))
            return true;
        var operation = operations[operandIndex];
        if (operation.Operand.Kind is IrOperandKind.Literal or IrOperandKind.Column or IrOperandKind.CaptureSlot
            or IrOperandKind.StaticMember or IrOperandKind.PositionalParameter)
            return true;
        if (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int convertedIndex
            && (uint)convertedIndex < (uint)operations.Length
            && (TypeFacts.TryGetNumericConversion(operations[convertedIndex].ResultType, operation.ResultType, out _)
                || (Nullable.GetUnderlyingType(operations[convertedIndex].ResultType)
                    ?? operations[convertedIndex].ResultType)
                == (Nullable.GetUnderlyingType(operation.ResultType)
                    ?? operation.ResultType)
                || operation.ResultType == typeof(object)))
            return ValidateDecodedScalarMemberOperandNoRead(visitor, analysis, operations, convertedIndex);
        if (TryReadDecodedStringConstructor(operations, operandIndex, out _, out var countIndex))
            return ValidateDecodedStringConstructorCount(visitor, analysis, operations, countIndex);
        return ValidateDecodedStringConstructorCount(visitor, analysis, operations, operandIndex);
    }

    private static bool TryValidateDecodedScalarMemberStringCallReceiver(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, int receiverIndex)
    {
        var call = operations[receiverIndex];
        if (call.NodeType != ExpressionType.Call || call.Symbol is not MethodInfo method
            || !call.HasCallReceiver || method.DeclaringType != typeof(string)
            || call.CallOperands is not { Length: > 0 } arguments)
            return false;
        if (method.Name is nameof(string.PadLeft) or nameof(string.PadRight))
        {
            if (arguments.Length is not (2 or 3) || operations[arguments[1]].ResultType != typeof(int)
                || (arguments.Length == 3 && operations[arguments[2]].Operand is not
                    { Kind: IrOperandKind.Literal, LiteralValue: char }))
                return false;
        }
        else
        {
            var supported = method.Name switch
            {
                nameof(string.ToUpper) or nameof(string.ToUpperInvariant) or nameof(string.ToLower)
                    or nameof(string.ToLowerInvariant) or nameof(string.Trim) or nameof(string.TrimStart)
                    or nameof(string.TrimEnd) => arguments.Length == 1,
                nameof(string.Substring) or nameof(string.Remove) => arguments.Length is 2 or 3
                    && operations[arguments[1]].ResultType == typeof(int)
                    && (arguments.Length == 2 || operations[arguments[2]].ResultType == typeof(int)),
                nameof(string.Replace) => arguments.Length == 3
                    && operations[arguments[1]].ResultType == typeof(string)
                    && operations[arguments[2]].ResultType == typeof(string),
                nameof(string.Insert) => arguments.Length == 3
                    && operations[arguments[1]].ResultType == typeof(int)
                    && operations[arguments[2]].ResultType == typeof(string),
                _ => false,
            };
            if (!supported)
                return false;
        }
        foreach (var argument in arguments)
            if (!ValidateDecodedScalarMemberOperandNoRead(visitor, analysis, operations, argument))
                return false;
        return true;
    }

    private static bool TryRenderDecodedFormat(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation call, out string sql, QueryAnalysis? analysis = null)
    {
        sql = "";
        if (call.Symbol is not MethodInfo { DeclaringType: var owner, Name: nameof(string.Format) } method
            || owner != typeof(string) || !method.IsStatic || call.CallOperands is not { Length: >= 2 } arguments)
            return false;
        var parameters = method.GetParameters();
        var offset = parameters.Length > 0 && typeof(IFormatProvider).IsAssignableFrom(parameters[0].ParameterType) ? 1 : 0;
        var formatIndex = offset;
        if (arguments.Length <= formatIndex
            || operations[arguments[formatIndex]].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string format })
            return false;
        if (offset == 1 && !IsInvariantFormatProvider(operations, operations[arguments[0]]))
            throw new NotSupportedException("string.Format is only supported with CultureInfo.InvariantCulture; the current/other cultures have no portable SQL form.");

        var values = new List<int>();
        if (arguments.Length - formatIndex == 2
            && operations[arguments[formatIndex + 1]].ArrayElements is { } array)
            values.AddRange(array);
        else
            values.AddRange(arguments.Skip(formatIndex + 1));
        var parts = CompositeFormat.Parse(format);
        var pieces = new List<string>(parts.Count);
        for (var partIndex = 0; partIndex < parts.Count; partIndex++)
        {
            var part = parts[partIndex];
            if (part.Literal is not null)
            {
                pieces.Add(visitor.RenderStringLiteral(part.Literal));
                continue;
            }
            var valueIndex = StringFormatTranslator.ResolveIndex(part, values.Count);
            if (!TryRenderDecodedFormatValue(visitor, analysis, operations, values[valueIndex],
                out var renderedValue, out var valueType))
                return false;
            pieces.Add(StringFormatTranslator.RenderDecodedPart(visitor, renderedValue, valueType, part));
        }
        sql = StringFormatTranslator.ComposeDecodedPieces(visitor, pieces);
        return true;

        static bool IsInvariantFormatProvider(IrOperation[] operations, IrOperation provider)
        {
            while (provider.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                && provider.ChildIndex is int child
                && (uint)child < (uint)operations.Length)
                provider = operations[child];
            return provider.Operand is { Kind: IrOperandKind.Literal, LiteralValue: null }
                || provider.Operand is { Kind: IrOperandKind.Literal, LiteralValue: CultureInfo culture }
                    && ReferenceEquals(culture, CultureInfo.InvariantCulture)
                || provider.Operand is { Kind: IrOperandKind.StaticMember }
                    && provider.Symbol is PropertyInfo { DeclaringType: var declaring, Name: nameof(CultureInfo.InvariantCulture) }
                    && declaring == typeof(CultureInfo);
        }
    }

    private static bool TryRenderDecodedFormatValue(BaseExpressionVisitor visitor, QueryAnalysis? analysis,
        IrOperation[] operations, int operandIndex, out string sqlValue, out Type valueType)
    {
        sqlValue = "";
        var outer = operations[operandIndex];
        var value = outer;
        var valueIndex = operandIndex;
        while (value.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && value.ResultType == typeof(object) && value.OperatorMethod is null
            && value.ChildIndex is int unboxed
            && (uint)unboxed < (uint)operations.Length)
        {
            valueIndex = unboxed;
            value = operations[unboxed];
        }
        valueIndex = UnwrapDecodedNullableValue(operations, valueIndex);
        value = operations[valueIndex];
        valueType = value.ResultType;
        if (analysis is not null)
        {
            if (AnalysisComputedSource(analysis, outer.InstructionIndex, out var source, out var handles)
                || AnalysisComputedSource(analysis, value.InstructionIndex, out source, out handles))
            {
                if (!ReferenceEquals(visitor.QueryProvider, analysis.CommandRef)
                    || !source!.TryEvaluate(analysis.CommandRef, handles, out var evaluated))
                    return false;
                using var child = visitor.Clone();
                child.EmitPreparedFoldedParameter(evaluated, stable: false, source);
                sqlValue = child.ToString();
                return true;
            }
            if (value.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                && TryRenderDecodedNumericConversion(visitor, analysis, operations, valueIndex, out sqlValue))
                return true;
            if (TryGetDecodedStringConstructorArithmetic(value, out _, out _, out _)
                && TryRenderDecodedStringConstructorCount(visitor, analysis, operations, valueIndex, out sqlValue))
                return true;
            if (TryRenderDecodedStringConstructor(visitor, analysis, operations, valueIndex, out sqlValue))
                return true;
            if (TryRenderDecodedAggregateOperand(visitor, analysis, operations, valueIndex, out sqlValue))
                return true;
            if (value.NodeType == ExpressionType.Call
                && (TryRenderDecodedFormat(visitor, operations, value, out sqlValue, analysis)
                    || TryRenderFormattedToString(visitor, operations, value, out sqlValue, analysis)))
                return true;
            if (TryRenderDecodedStringConstructorCount(visitor, analysis, operations, valueIndex, out sqlValue))
                return true;
        }
        if (value.Operand is { Kind: IrOperandKind.Column }
            && TryRenderDecodedString(visitor, operations, value, false, out sqlValue, value.ResultType))
            return true;
        return TryRenderPureOperand(visitor, operations, value, out sqlValue);

        static bool AnalysisComputedSource(QueryAnalysis analysis, int instruction,
            out ParameterSource? source, out object?[]? handles)
        {
            source = analysis.FindComputedSource(instruction);
            handles = null;
            return source is not null
                && InvocationSlotBinder.TryResolveSourceHandles(source, analysis.Captures, analysis.Handles, out handles);
        }
    }

    private static bool TryRenderConcatWithComputedArguments(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation call, out string sql)
    {
        sql = "";
        if (call.Symbol is not MethodInfo { DeclaringType: var owner, Name: nameof(string.Concat), IsStatic: true }
            || owner != typeof(string) || call.CallOperands is not { Length: >= 2 } arguments)
            return false;
        var fragments = new string[arguments.Length];
        var computedSources = new ParameterSource?[arguments.Length];
        var computedHandles = new object?[]?[arguments.Length];
        var hasComputed = false;
        for (var i = 0; i < arguments.Length; i++)
        {
            var operand = operations[arguments[i]];
            if (analysis.FindComputedSource(operand.InstructionIndex) is { } source
                && InvocationSlotBinder.TryResolveSourceHandles(source, analysis.Captures, analysis.Handles, out var handles))
            {
                computedSources[i] = source;
                computedHandles[i] = handles;
                hasComputed = true;
            }
            else if (TryRenderDecodedAggregateOperand(visitor, analysis, operations, arguments[i], out fragments[i]))
            {
            }
            else if (!TryRenderPureOperand(visitor, operations, operand, out fragments[i]))
                return false;
        }
        if (hasComputed)
        {
            if (!ReferenceEquals(visitor.QueryProvider, analysis.CommandRef))
                return false;
            for (var i = 0; i < arguments.Length; i++)
            {
                if (computedSources[i] is not { } source)
                    continue;
                if (!source.TryEvaluate(analysis.CommandRef, computedHandles[i], out var value))
                    return false;
                using var child = visitor.Clone();
                child.EmitPreparedFoldedParameter(value, stable: false, source);
                fragments[i] = child.ToString();
            }
        }
        sql = ScalarFunctionTranslator.RenderConcat(visitor, fragments);
        return true;
    }

    private static bool TryRenderFormattedToString(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation call, out string sql, QueryAnalysis? analysis = null)
    {
        sql = "";
        if (call.Symbol is not MethodInfo { Name: nameof(ToString) } || !call.HasCallReceiver
            || call.CallOperands is not [var receiver, var formatIndex]
            || operations[formatIndex].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string format })
            return false;
        var type = Nullable.GetUnderlyingType(operations[receiver].ResultType) ?? operations[receiver].ResultType;
        if (type != typeof(DateTime) && type != typeof(DateTimeOffset)
            && type != typeof(decimal) && !type.IsPrimitive)
            return false;
        if (!TryRenderDecodedFormatValue(visitor, analysis, operations, receiver, out var value, out _))
            return false;
        sql = StringFormatTranslator.RenderDecodedFormat(visitor, "{0:" + format + "}", [value],
            [operations[receiver].ResultType]);
        return true;
    }

    private static bool TryRenderInlineTupleElement(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation operation, out string sql, QueryAnalysis? analysis = null)
    {
        sql = "";
        if (operation.NodeType != ExpressionType.MemberAccess || operation.ChildIndex is not int receiver
            || operation.Symbol is not { DeclaringType: { } owner } member || !TypeFacts.IsTupleLike(owner)
            || !ProjectionAliasCache.TryParseItemPosition(member.Name, out var position))
            return false;
        var tuple = operations[receiver];
        var operands = tuple.NodeType switch
        {
            ExpressionType.New => tuple.ConstructorOperands,
            ExpressionType.Call when tuple.Symbol is MethodInfo { DeclaringType: var type, Name: nameof(Tuple.Create) }
                && type == typeof(Tuple) => tuple.CallOperands,
            _ => null,
        };
        if (operands is not null)
        {
            if ((uint)(position - 1) >= (uint)operands.Length)
                return false;
            var selectedIndex = operands[position - 1];
            var selected = operations[selectedIndex];
            // Keep parameter-free tuple construction on the existing folding path.
            if (selected.Operand.Kind == IrOperandKind.Column)
                return TryRenderDecodedString(visitor, operations, selected, false, out sql);
            return analysis is not null
                && TryRenderDecodedStringConstructorCount(visitor, analysis, operations, selectedIndex, out sql);
        }
        if (!visitor.Dialect.SupportsTupleFunctions || visitor.Dialect.Tuple is not { } tupleRenderer)
            return false;
        string tupleSql;
        if (tuple.Operand is { Kind: IrOperandKind.Column })
        {
            if (!TryRenderDecodedString(visitor, operations, tuple, false, out tupleSql, tuple.ResultType))
                return false;
        }
        else if (!TryRenderTuple(visitor, operations, tuple, out tupleSql, analysis: analysis)
            && !TryRenderPureOperand(visitor, operations, tuple, out tupleSql))
            return false;
        var rendered = tupleRenderer.RenderElement(tupleSql, position);
        if (rendered is null)
            return false;
        sql = rendered;
        return true;
    }

    private static bool TryRenderTuple(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation operation, out string sql, bool directComparison = false, QueryAnalysis? analysis = null)
    {
        sql = "";
        if (!TypeFacts.IsTupleLike(operation.ResultType)
            || !visitor.Dialect.SupportsTupleFunctions || visitor.Dialect.Tuple is not { } tuple
            || (TupleSqlTranslator.IsFlatRowConstructor(tuple) && !(directComparison && visitor.IsPredicateContext)))
            return false;
        var operands = operation.NodeType switch
        {
            ExpressionType.New => operation.ConstructorOperands,
            ExpressionType.Call when !operation.HasCallReceiver
                && operation.Symbol is MethodInfo { DeclaringType: var owner, Name: nameof(Tuple.Create) }
                && owner == typeof(Tuple) => operation.CallOperands,
            _ => null,
        };
        if (operands is null)
            return false;
        var fields = new string[operands.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            if (analysis is not null)
            {
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operands[i], out fields[i]))
                    return false;
            }
            else if (!TryRenderPureOperand(visitor, operations, operations[operands[i]], out fields[i]))
                return false;
        }
        sql = TupleSqlTranslator.RenderFields(tuple, fields);
        return true;
    }

    private static bool TryRenderDecodedWindow(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation operation, out string sql, string? boundFraction = null,
        IReadOnlyDictionary<int, string?>? boundKeys = null, bool hasBoundFrame = false, WindowFrame? boundFrame = null)
    {
        sql = "";
        if (operation.Symbol is not MethodInfo { DeclaringType: var owner, Name: nameof(WindowFunction<int>.Over) } overMethod
            || owner is null || !owner.IsGenericType || owner.GetGenericTypeDefinition() != typeof(WindowFunction<>)
            || !operation.HasCallReceiver
            || operation.CallOperands is not { Length: >= 2 and <= 4 } over)
            return false;
        var function = operations[over[0]];
        string? nullTreatment = null;
        if (function.Symbol is MethodInfo marker && marker.DeclaringType == owner
            && function.CallOperands is [var original])
        {
            nullTreatment = marker.Name switch
            {
                nameof(WindowFunction<int>.IgnoreNulls) => ") ignore nulls",
                nameof(WindowFunction<int>.RespectNulls) => ") respect nulls",
                _ => null,
            };
            if (nullTreatment is null || visitor.Dialect is not SqlDialectBase { SupportsWindowNullTreatment: true })
                return false;
            function = operations[original];
        }
        if (function is not { HasCallReceiver: true, CallOperands: { } arguments,
                Symbol: MethodInfo { DeclaringType: var functionOwner, Name: var name } })
            return false;
        var median = (functionOwner == typeof(SqlServerFunctions) || functionOwner == typeof(MySqlFunctions))
            && name == nameof(SqlServerFunctions.median);
        if (functionOwner == typeof(MySqlFunctions) && name == nameof(MySqlFunctions.percentile))
            throw new NotSupportedException(
                $"The percentile function is not supported by {AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect)}.");
        var mapped = median ? "percentile_cont" : functionOwner == typeof(CommonFunctions) || functionOwner == typeof(ClickHouseFunctions)
            ? WindowSql.MapWindowFunctionName(name) : null;
        if (mapped is null)
            return false;
        if (median && !visitor.Dialect.SupportsPercentileWindow)
            throw new NotSupportedException(
                $"The median function is not supported by {AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect)}.");
        if (nullTreatment is not null && mapped is not ("lag" or "lead" or "first_value" or "last_value" or "nth_value"))
            return false;

        string? argument = null;
        string? functionParameters = null;
        string? orderedSetFraction = null;
        var parameterCount = WindowSql.MapWindowParameterCount(name);
        switch (mapped)
        {
            case "percentile_cont" or "percentile_disc":
                if (!visitor.Dialect.SupportsPercentileWindow)
                    throw new NotSupportedException(
                        $"The {mapped} function is not supported by {AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect)}.");
                if (arguments.Length != (median ? 2 : 3))
                    return false;
                if (median)
                    orderedSetFraction = "0.5";
                else if (boundFraction is not null)
                    orderedSetFraction = boundFraction;
                else
                {
                    var fraction = operations[arguments[1]];
                    if (fraction.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: double value })
                        return false;
                    AdvancedAggregateTranslator.ValidateFraction(value, mapped, AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect));
                    if (!TryRenderDecodedMapLambdaBody(visitor, analysis, operations, arguments[1], out orderedSetFraction))
                        return false;
                }
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, arguments[^1], out argument))
                    return false;
                break;
            case "row_number" or "rank" or "dense_rank" when arguments.Length == 1:
                break;
            case "count" when arguments.Length == 1:
                argument = "*";
                break;
            case "percent_rank" or "cume_dist" when arguments.Length == 1 && visitor.Dialect.SupportsPercentRankCumeDist:
                break;
            case "ntile" when arguments.Length == 2:
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, arguments[1], out argument))
                    return false;
                break;
            case "count" or "sum" or "avg" or "min" or "max" when arguments.Length == 2:
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, arguments[1], out argument))
                    return false;
                if (mapped == "avg")
                    argument = visitor.Dialect.MakeAverageArgument(argument, operations[arguments[1]].ResultType);
                break;
            case "lag" or "lead" or "first_value" or "last_value" or "nth_value" or "lagInFrame" or "leadInFrame":
                if (arguments.Length < 2 || mapped == "nth_value" && !visitor.Dialect.SupportsNthValue
                    || (mapped is "lagInFrame" or "leadInFrame") && !visitor.Dialect.SupportsInFrameWindowFunctions)
                    return false;
                var fragments = new string[arguments.Length - 1];
                for (var i = 1; i < arguments.Length; i++)
                    if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, arguments[i], out fragments[i - 1]))
                        return false;
                argument = string.Join(", ", fragments);
                break;
            default:
                if (functionOwner != typeof(ClickHouseFunctions) || arguments.Length <= parameterCount + 1)
                    return false;
                if (parameterCount > 0)
                {
                    if (visitor.Dialect.ClickHouseAggregates is not { } aggregates || !aggregates.Supports(name))
                        return false;
                }
                else if (mapped != "nonNegativeDerivative"
                    || visitor.Dialect.ScalarFunctions is not { } scalars || !scalars.Supports(name))
                    return false;
                var providerArguments = new string[arguments.Length - 1];
                for (var i = 0; i < providerArguments.Length; i++)
                    if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, arguments[i + 1], out providerArguments[i]))
                        return false;
                if (parameterCount > 0)
                    functionParameters = string.Join(", ", providerArguments.AsSpan(0, parameterCount).ToArray());
                argument = string.Join(", ", providerArguments.AsSpan(parameterCount).ToArray());
                break;
        }

        var parameters = overMethod.GetParameters();
        if (parameters.Length != over.Length - 1)
            return false;
        if (over is [_, var named] && parameters[0].Name == "windowName")
        {
            if (!visitor.Dialect.SupportsNamedWindows
                || operations[named].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: string windowName }
                || !WindowSql.IsValidWindowName(windowName))
                return false;
            sql = WindowFunctionTranslator.RenderDecodedWindow(visitor, mapped, argument, operation.ResultType,
                null, null, null, windowName, nullTreatment, functionParameters, orderedSetFraction);
            return true;
        }
        string? partitionSql = null;
        string? orderSql = null;
        IrOperation? frameOperand = null;
        for (var i = 0; i < parameters.Length; i++)
        {
            var operand = operations[over[i + 1]];
            if (parameters[i].Name == "partitionBy")
            {
                if (boundKeys?.TryGetValue(i, out partitionSql) != true
                    && !TryRenderWindowKeys(visitor, analysis, operations, operand, false, out partitionSql))
                    return false;
            }
            else if (parameters[i].Name == "orderBy")
            {
                if (boundKeys?.TryGetValue(i, out orderSql) != true
                    && !TryRenderWindowKeys(visitor, analysis, operations, operand, true, out orderSql))
                    return false;
            }
            else if (parameters[i].ParameterType == typeof(WindowFrame))
                frameOperand = operand;
            else
                return false;
        }
        WindowFrame? windowFrame;
        if (hasBoundFrame)
            windowFrame = boundFrame;
        else if (frameOperand is null)
            windowFrame = null;
        else if (!TryDecodeWindowFrame(visitor, analysis, operations, frameOperand, out windowFrame))
            return false;
        if ((windowFrame?.Type == WindowFrameType.Groups && !visitor.Dialect.SupportsWindowFrameGroups)
            || (windowFrame?.Exclusion is not null && !visitor.Dialect.SupportsWindowFrameExclusion))
            return false;
        if (median && (orderSql is not null || windowFrame is not null))
            return false;

        sql = WindowFunctionTranslator.RenderDecodedWindow(visitor, mapped, argument, operation.ResultType,
            partitionSql, orderSql, windowFrame, nullTreatment: nullTreatment, functionParameters: functionParameters,
            orderedSetFraction: orderedSetFraction);
        return true;
    }

    private static void ValidateDecodedClickHouseSqidEncode(IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        if (operation.NodeType == ExpressionType.NewArrayInit && operation.ArrayElements is { Length: 0 })
            throw new NotSupportedException(
                "The sqid_encode function requires at least one value: ClickHouse rejects sqidEncode() " +
                "with NUMBER_OF_ARGUMENTS_DOESNT_MATCH, so the empty call has no result to declare.");
    }

    private static void ValidateDecodedClickHouseBech32Encode(IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.NodeType == ExpressionType.Constant
            && operation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: null })
            return;
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: int value }
            || value is < 0 or > 31)
            throw new NotSupportedException(
                "The bech32_encode witness version must be a compile-time constant in 0..31: 0 selects " +
                "Bech32 and 1..31 select Bech32m.");
    }

    private static bool TryRenderDecodedClickHouseEncoding(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        if (method.Name != nameof(ClickHouseFunctions.sqid_encode))
            return TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql);
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars)
            return false;
        var array = operations[callOperands[1]];
        if (array.NodeType != ExpressionType.NewArrayInit || array.ArrayElements is not { } elements)
            throw new NotSupportedException("The array arguments must be inline expressions, not a captured array.");
        var rendered = new string[elements.Length];
        for (var i = 0; i < elements.Length; i++)
        {
            if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, elements[i], out rendered[i]))
                return false;
        }
        sql = scalars.Render(method.Name, rendered);
        return true;
    }

    private static bool IsDecodedClickHouseMapMember(string name) => name
        is nameof(ClickHouseFunctions.map_subtract)
        or nameof(ClickHouseFunctions.map_update)
        or nameof(ClickHouseFunctions.map_reverse_sort)
        or nameof(ClickHouseFunctions.map_partial_sort)
        or nameof(ClickHouseFunctions.map_from_arrays)
        or nameof(ClickHouseFunctions.map_populate_series)
        or nameof(ClickHouseFunctions.extract_key_value_pairs);

    private static bool IsDecodedNullConstant(IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        return operation.NodeType == ExpressionType.Constant
            && operation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: null };
    }

    private static void ValidateDecodedClickHouseMapMember(IrOperation[] operations, MethodInfo method,
        string name, int[] callOperands)
    {
        var generics = method.IsGenericMethod ? method.GetGenericArguments() : [];
        if (generics.Length == 2)
        {
            var key = generics[0];
            var value = generics[1];
            if (key.IsValueType && Nullable.GetUnderlyingType(key) is not null)
                throw new NotSupportedException(
                    $"The {name} function is refused for the key type {key.Name}: ClickHouse cannot have a " +
                    "Nullable(.) key in a Map (BAD_ARGUMENTS), so the result type cannot be declared.");
            if (value.IsValueType && Nullable.GetUnderlyingType(value) is not null
                && name is nameof(ClickHouseFunctions.map_subtract)
                    or nameof(ClickHouseFunctions.map_update)
                    or nameof(ClickHouseFunctions.map_populate_series))
                throw new NotSupportedException(
                    $"The {name} function is refused for the value type {value.Name}: a Nullable Map value " +
                    "cannot be promoted against a non-nullable operand (DATA_TYPE_CANNOT_BE_PROMOTED), so the " +
                    "declared key/value array cannot be produced from the server Map.");
            if (name == nameof(ClickHouseFunctions.map_populate_series))
            {
                var leaf = Nullable.GetUnderlyingType(key) ?? key;
                if (leaf != typeof(sbyte) && leaf != typeof(byte) && leaf != typeof(short)
                    && leaf != typeof(ushort) && leaf != typeof(int) && leaf != typeof(uint)
                    && leaf != typeof(long) && leaf != typeof(ulong))
                    throw new NotSupportedException(
                        $"The map_populate_series function is refused for the key type {key.Name}: the server " +
                        "requires a signed or unsigned integer key (ILLEGAL_TYPE_OF_ARGUMENT).");
            }
        }
        void RefuseNull(int parameterIndex)
        {
            if (callOperands.Length > parameterIndex && IsDecodedNullConstant(operations, callOperands[parameterIndex]))
                throw new NotSupportedException(
                    $"The {name} function is refused for a null operand: a ClickHouse Map, Array or data string " +
                    "is not NULL-able in that position, and the server rejects the call instead of returning NULL.");
        }
        switch (name)
        {
            case nameof(ClickHouseFunctions.map_subtract):
            case nameof(ClickHouseFunctions.map_update):
                RefuseNull(1);
                RefuseNull(2);
                break;
            case nameof(ClickHouseFunctions.map_reverse_sort):
                RefuseNull(1);
                break;
            case nameof(ClickHouseFunctions.map_partial_sort):
                RefuseNull(2);
                break;
            case nameof(ClickHouseFunctions.map_populate_series):
                RefuseNull(1);
                break;
            case nameof(ClickHouseFunctions.map_from_arrays):
                RefuseNull(1);
                RefuseNull(2);
                break;
            case nameof(ClickHouseFunctions.extract_key_value_pairs):
                RefuseNull(1);
                break;
        }
    }

    private static bool TryRenderDecodedClickHouseMapConstructor(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars)
            return false;
        var arrayOperation = operations[callOperands[1]];
        if (arrayOperation.NodeType != ExpressionType.NewArrayInit || arrayOperation.ArrayElements is not { } pairs)
            throw new NotSupportedException("The map key/value pairs must be inline tuples, not a captured array.");
        var rendered = new List<string>(pairs.Length * 2);
        for (var i = 0; i < pairs.Length; i++)
        {
            var pair = operations[pairs[i]];
            if (pair.NodeType != ExpressionType.Call || pair.HasCallReceiver
                || pair.Symbol is not MethodInfo { DeclaringType: var owner, Name: nameof(Tuple.Create) }
                || owner != typeof(Tuple)
                || pair.CallOperands is not [var keyIndex, var valueIndex])
                throw new NotSupportedException("The map key/value pairs must be inline tuples, not a captured array.");
            if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, keyIndex, out var key)
                || !TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, valueIndex, out var value))
                return false;
            rendered.Add(key);
            rendered.Add(value);
        }
        sql = scalars.Render(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedClickHouseMapOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.NodeType == ExpressionType.Call && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var owner, Name: nameof(ClickHouseFunctions.map) }
            && owner == typeof(ClickHouseFunctions)
            && operation.CallOperands is { } nestedOperands
            && TryRenderDecodedClickHouseMapConstructor(visitor, analysis, operations,
                (MethodInfo)operation.Symbol, nestedOperands, out sql))
            return true;
        if (operation.Operand is { Kind: IrOperandKind.Column })
            return TryRenderDecodedString(visitor, operations, operation, false, out sql, operation.ResultType);
        if (operation.Operand is { Kind: IrOperandKind.StaticMember, Member: { } staticMember }
            && staticMember is FieldInfo or PropertyInfo)
        {
            Expression staticSource;
            try
            {
                staticSource = staticMember is FieldInfo staticField
                    ? Expression.Field(null, staticField)
                    : Expression.Property(null, (PropertyInfo)staticMember);
            }
            catch (ArgumentException)
            {
                return false;
            }
            var staticValue = InValuesEvaluator.Evaluate(staticSource, visitor.QueryProvider);
            if (staticValue is null)
                throw new NotSupportedException(
                    $"{operation.ResultType.Name} map operand must not be null; the map helpers require a map value " +
                    "or an inline map(...) constructor.");
            if (!IsClickHouseMapValue(staticValue))
                throw new NotSupportedException(
                    $"{staticValue.GetType().Name} map operand must be a dictionary; the map helpers require a map " +
                    "value or an inline map(...) constructor.");
            using var staticVisitor = visitor.Clone();
            var staticName = staticVisitor.ParameterProvider.GetParamName();
            var staticParameter = staticVisitor.TryAddCapturedParameter(staticName, staticValue, staticSource);
            staticVisitor.EmitParameter(staticParameter);
            sql = staticVisitor.ToString();
            return true;
        }
        if (operation.Operand is { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            && (uint)slot < (uint)analysis.Captures.Length
            && (uint)slot < (uint)(analysis.Result?.Slots.Length ?? analysis.SlotSources.Length))
        {
            var slotSource = analysis.Result is { } result && (uint)slot < (uint)result.Slots.Length
                ? result.TryCreateSlotSource(slot)
                : ParameterSource.TryCreate(analysis.SlotSources[slot]);
            var values = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
            var capturedValue = values.ReadSlot(analysis, slot, visitor.QueryProvider);
            if (capturedValue is null)
                throw new NotSupportedException(
                    $"{operation.ResultType.Name} map operand must not be null; the map helpers require a map value " +
                    "or an inline map(...) constructor.");
            if (!IsClickHouseMapValue(capturedValue))
                throw new NotSupportedException(
                    $"{capturedValue.GetType().Name} map operand must be a dictionary; the map helpers require a map " +
                    "value or an inline map(...) constructor.");
            using var capturedVisitor = visitor.Clone();
            var name = capturedVisitor.ParameterProvider.GetParamName();
            var parameter = new Parameter(name, capturedValue) { Source = slotSource };
            capturedVisitor.Params.Add(parameter);
            capturedVisitor.EmitParameter(parameter);
            sql = capturedVisitor.ToString();
            return true;
        }
        return TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool IsClickHouseMapValue(object value)
    {
        foreach (var contract in value.GetType().GetInterfaces())
        {
            if (!contract.IsGenericType)
                continue;
            var definition = contract.GetGenericTypeDefinition();
            if (definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>))
                return true;
        }
        return false;
    }

    private static bool TryRenderDecodedClickHouseMapMember(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars)
            return false;
        var name = method.Name;
        string[] rendered;
        if (name == nameof(ClickHouseFunctions.map_from_arrays))
        {
            if (!TryRenderDecodedClickHouseArrayArgument(visitor, analysis, operations, callOperands[1], out var keys)
                || !TryRenderDecodedClickHouseArrayArgument(visitor, analysis, operations, callOperands[2], out var values))
                return false;
            rendered = [keys, values];
        }
        else if (name is nameof(ClickHouseFunctions.map_subtract) or nameof(ClickHouseFunctions.map_update))
        {
            if (!TryRenderDecodedClickHouseMapOperand(visitor, analysis, operations, callOperands[1], out var left)
                || !TryRenderDecodedClickHouseMapOperand(visitor, analysis, operations, callOperands[2], out var right))
                return false;
            rendered = [left, right];
        }
        else if (name is nameof(ClickHouseFunctions.map_reverse_sort)
            or nameof(ClickHouseFunctions.map_populate_series))
        {
            if (!TryRenderDecodedClickHouseMapOperand(visitor, analysis, operations, callOperands[1], out var map))
                return false;
            if (parameters.Length == 1)
                rendered = [map];
            else if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[2], out var amount))
                return false;
            else
                rendered = [map, amount];
        }
        else if (name == nameof(ClickHouseFunctions.map_partial_sort))
        {
            if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[1], out var amount)
                || !TryRenderDecodedClickHouseMapOperand(visitor, analysis, operations, callOperands[2], out var map))
                return false;
            rendered = [amount, map];
        }
        else
        {
            rendered = new string[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                    return false;
            }
        }
        var call = scalars.Render(name, rendered);
        var resultType = ClickHouseNativeFunctionTranslator.MakeDeclaredTypeName(visitor.Dialect, method.ReturnType);
        sql = $"cast(arrayZip(mapKeys({call}), mapValues({call})) as {resultType})";
        return true;
    }

    private static bool TryRenderDecodedClickHouseMapSort(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        var parameters = method.GetParameters();
        if (parameters.Length != 1 || callOperands.Length != 2
            || !TryRenderDecodedClickHouseMapOperand(visitor, analysis, operations, callOperands[1], out var map))
            return false;
        var tuple = FreshDecodedMapSortIdentifier(operations, callOperands[1]);
        var lowered = $"arraySort({tuple} -> {tuple}.1, arrayZip(mapKeys({map}), mapValues({map})))";
        var resultType = ClickHouseNativeFunctionTranslator.MakeDeclaredTypeName(visitor.Dialect, method.ReturnType);
        sql = $"cast({lowered} as {resultType})";
        return true;
    }

    private static string FreshDecodedMapSortIdentifier(IrOperation[] operations, int operandIndex)
    {
        var candidate = "_t";
        for (var suffix = 2; DecodedMapOperandUsesIdentifier(operations, operandIndex, candidate); suffix++)
            candidate = "_t" + suffix.ToString(CultureInfo.InvariantCulture);
        return candidate;
    }

    private static bool DecodedMapOperandUsesIdentifier(IrOperation[] operations, int rootIndex, string name)
    {
        var pending = new Stack<int>();
        var visited = new HashSet<int>();
        pending.Push(rootIndex);
        while (pending.Count > 0)
        {
            var index = pending.Pop();
            if ((uint)index >= (uint)operations.Length || !visited.Add(index))
                continue;
            var operation = operations[index];
            if (operation.NodeType == ExpressionType.MemberAccess && operation.Symbol?.Name == name)
                return true;
            if (operation.ChildIndex is int child)
                pending.Push(child);
            if (operation.RightChildIndex is int right)
                pending.Push(right);
            if (operation.FalseChildIndex is int whenFalse)
                pending.Push(whenFalse);
            if (operation.LookupKeyIndex is int lookup)
                pending.Push(lookup);
            if (operation.CallOperands is { } callOperands)
                foreach (var operand in callOperands)
                    pending.Push(operand);
            if (operation.ConstructorOperands is { } constructorOperands)
                foreach (var operand in constructorOperands)
                    pending.Push(operand);
            if (operation.ArrayElements is { } elements)
                foreach (var element in elements)
                    pending.Push(element);
        }
        return false;
    }

    private static bool TryRenderDecodedClickHouseMapLambda(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        var parameters = method.GetParameters();
        if (parameters.Length != 2 || callOperands.Length != 3
            || visitor.Dialect.ScalarFunctions is not { } scalars)
            return false;
        var lambdaIndex = callOperands[1];
        var lambdaOperation = operations[lambdaIndex];
        if (lambdaOperation.NodeType == ExpressionType.Quote
            && lambdaOperation.ChildIndex is int quoted
            && (uint)quoted < (uint)operations.Length
            && operations[quoted].NodeType == ExpressionType.Lambda)
        {
            lambdaIndex = quoted;
            lambdaOperation = operations[quoted];
        }
        if (lambdaOperation.NodeType != ExpressionType.Lambda)
            throw new NotSupportedException(
                $"The {method.Name} function requires an inline lambda argument: a lambda held in a variable " +
                "or a delegate is not part of the query expression tree, so its body cannot be translated.");
        if (lambdaOperation.ChildIndex is not int bodyIndex || (uint)bodyIndex >= (uint)operations.Length)
            return false;
        if (lambdaOperation.ParameterTypes is { Length: var parameterCount } && parameterCount != 2)
            throw new NotSupportedException($"The {method.Name} lambda must have exactly two parameters (key, value).");
        var declarations = lambdaOperation.LambdaParameters;
        if (declarations is null)
            return false;
        if (declarations.Length != 2)
            throw new NotSupportedException($"The {method.Name} lambda must have exactly two parameters (key, value).");
        if (!CanRenderDecodedMapLambdaBody(operations, bodyIndex))
            return false;

        var isFilter = method.Name == nameof(ClickHouseFunctions.map_filter);
        string? filterTuple = null;
        if (isFilter)
        {
            var identifiers = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < declarations.Length; i++)
                if (!string.IsNullOrEmpty(declarations[i].Name))
                    identifiers.Add(declarations[i].Name!);
            CollectDecodedIdentifiers(operations, bodyIndex, identifiers);
            CollectDecodedIdentifiers(operations, callOperands[2], identifiers);
            var candidate = "_t";
            for (var suffix = 2; identifiers.Contains(candidate); suffix++)
                candidate = "_t" + suffix.ToString(CultureInfo.InvariantCulture);
            filterTuple = candidate;
        }

        var firstName = filterTuple is null ? IdentifierOrEmpty(declarations[0].Name, "k") : filterTuple + ".1";
        var secondName = filterTuple is null ? IdentifierOrEmpty(declarations[1].Name, "v") : filterTuple + ".2";
        var parameterNames = new Dictionary<int, string>
        {
            [declarations[0].Id] = firstName,
            [declarations[1].Id] = secondName,
        };
        ResolveDecodedLambdaParameterNames(operations, bodyIndex, parameterNames);
        if (!TryRenderDecodedLambdaBody(visitor, analysis, operations, bodyIndex, out var body))
            return false;

        var lambdaSql = filterTuple is null
            ? $"({firstName}, {secondName}) -> {body}"
            : $"{filterTuple} -> {body}";
        if (!TryRenderDecodedClickHouseMapOperand(visitor, analysis, operations, callOperands[2], out var map))
            return false;

        if (method.Name is nameof(ClickHouseFunctions.map_all) or nameof(ClickHouseFunctions.map_exists))
        {
            sql = scalars.Render(method.Name, [lambdaSql, map]);
            return true;
        }

        var lowered = method.Name == nameof(ClickHouseFunctions.map_apply)
            ? $"arrayMap({lambdaSql}, mapKeys({map}), mapValues({map}))"
            : $"arrayFilter({lambdaSql}, arrayZip(mapKeys({map}), mapValues({map})))";
        sql = ClickHouseNativeFunctionTranslator.CastMapResult(visitor.Dialect, method.ReturnType, method.Name, lowered);
        return true;

        static string IdentifierOrEmpty(string? name, string fallback)
            => string.IsNullOrEmpty(name) ? fallback : name!;
    }

    private static bool CanRenderDecodedMapLambdaBody(IrOperation[] operations, int rootIndex)
    {
        return CanRenderDecodedMapLambdaValue(operations, rootIndex);

        static bool CanRenderDecodedMapLambdaValue(IrOperation[] operations, int rootIndex)
        {
            var index = rootIndex;
            while (IsDecodedLambdaTransparentConversion(operations, index, out var child))
                index = child;
            if ((uint)index >= (uint)operations.Length)
                return false;
            var operation = operations[index];
            if (operation.NodeType == ExpressionType.Conditional)
            {
                if (operation.ChildIndex is not int testIndex
                    || operation.RightChildIndex is not int whenTrueIndex
                    || operation.FalseChildIndex is not int whenFalseIndex
                    || HasDecodedMapLambdaConditionalOrLambda(operations, testIndex))
                    return false;
                return CanRenderDecodedMapLambdaValue(operations, whenTrueIndex)
                    && CanRenderDecodedMapLambdaValue(operations, whenFalseIndex);
            }
            return !HasDecodedMapLambdaConditionalOrLambda(operations, index);
        }
    }

    private static bool IsDecodedLambdaTransparentConversion(IrOperation[] operations, int index, out int child)
    {
        child = -1;
        if ((uint)index >= (uint)operations.Length)
            return false;
        var operation = operations[index];
        if (operation.NodeType is not (ExpressionType.Convert or ExpressionType.ConvertChecked)
            || operation.OperatorMethod is not null
            || operation.ChildIndex is not int conversionChild
            || (uint)conversionChild >= (uint)operations.Length)
            return false;
        child = conversionChild;
        return true;
    }

    private static bool HasDecodedMapLambdaConditionalOrLambda(IrOperation[] operations, int rootIndex)
    {
        var pending = new Stack<int>();
        var visited = new HashSet<int>();
        pending.Push(rootIndex);
        while (pending.Count > 0)
        {
            var index = pending.Pop();
            if ((uint)index >= (uint)operations.Length || !visited.Add(index))
                continue;
            var operation = operations[index];
            if (operation.NodeType is ExpressionType.Conditional or ExpressionType.Lambda)
                return true;
            if (operation.ChildIndex is int child)
                pending.Push(child);
            if (operation.RightChildIndex is int right)
                pending.Push(right);
            if (operation.FalseChildIndex is int whenFalse)
                pending.Push(whenFalse);
            if (operation.LookupKeyIndex is int lookup)
                pending.Push(lookup);
            if (operation.CallOperands is { } callOperands)
                foreach (var operand in callOperands)
                    pending.Push(operand);
            if (operation.ConstructorOperands is { } constructorOperands)
                foreach (var operand in constructorOperands)
                    pending.Push(operand);
            if (operation.ArrayElements is { } elements)
                foreach (var element in elements)
                    pending.Push(element);
        }
        return false;
    }

    private static void CollectDecodedIdentifiers(IrOperation[] operations, int rootIndex, HashSet<string> identifiers)
    {
        var pending = new Stack<int>();
        var visited = new HashSet<int>();
        pending.Push(rootIndex);
        while (pending.Count > 0)
        {
            var index = pending.Pop();
            if ((uint)index >= (uint)operations.Length || !visited.Add(index))
                continue;
            var operation = operations[index];
            if (operation.NodeType == ExpressionType.MemberAccess && operation.Symbol?.Name is { } memberName)
                identifiers.Add(memberName);
            if (operation.LambdaParameters is { } lambdaParameters)
                foreach (var parameter in lambdaParameters)
                    if (!string.IsNullOrEmpty(parameter.Name))
                        identifiers.Add(parameter.Name!);
            if (operation.ChildIndex is int child)
                pending.Push(child);
            if (operation.RightChildIndex is int right)
                pending.Push(right);
            if (operation.FalseChildIndex is int whenFalse)
                pending.Push(whenFalse);
            if (operation.LookupKeyIndex is int lookup)
                pending.Push(lookup);
            if (operation.CallOperands is { } callOperands)
                foreach (var operand in callOperands)
                    pending.Push(operand);
            if (operation.ConstructorOperands is { } constructorOperands)
                foreach (var operand in constructorOperands)
                    pending.Push(operand);
            if (operation.ArrayElements is { } elements)
                foreach (var element in elements)
                    pending.Push(element);
        }
    }

    private static void ResolveDecodedLambdaParameterNames(IrOperation[] operations, int rootIndex,
        IReadOnlyDictionary<int, string> parameterNames)
    {
        var pending = new Stack<int>();
        var visited = new HashSet<int>();
        pending.Push(rootIndex);
        while (pending.Count > 0)
        {
            var index = pending.Pop();
            if ((uint)index >= (uint)operations.Length || !visited.Add(index))
                continue;
            var operation = operations[index];
            if (operation.Operand is { Kind: IrOperandKind.LambdaParameter } operand
                && parameterNames.TryGetValue(operand.LambdaParameterId, out var sqlName))
            {
                operation.Operand = new IrOperand
                {
                    Kind = IrOperandKind.LambdaParameter,
                    ValueType = operand.ValueType,
                    LambdaParameterId = operand.LambdaParameterId,
                    LambdaParameterName = sqlName,
                    AliasOrdinal = -1,
                    SlotIndex = -1,
                };
            }
            if (operation.ChildIndex is int child)
                pending.Push(child);
            if (operation.RightChildIndex is int right)
                pending.Push(right);
            if (operation.FalseChildIndex is int whenFalse)
                pending.Push(whenFalse);
            if (operation.LookupKeyIndex is int lookup)
                pending.Push(lookup);
            if (operation.CallOperands is { } callOperands)
                foreach (var callOperand in callOperands)
                    pending.Push(callOperand);
            if (operation.ConstructorOperands is { } constructorOperands)
                foreach (var constructorOperand in constructorOperands)
                    pending.Push(constructorOperand);
            if (operation.ArrayElements is { } elements)
                foreach (var element in elements)
                    pending.Push(element);
        }
    }

    private static bool TryRenderDecodedLambdaBody(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql, bool emit = true)
    {
        var previousForceAlias = visitor.ForceAlias;
        visitor.ForceAlias = true;
        try
        {
            return TryRenderDecodedMapLambdaBody(visitor, analysis, operations, operandIndex, out sql, emit);
        }
        finally
        {
            visitor.ForceAlias = previousForceAlias;
        }
    }

    private static bool TryRenderDecodedMapLambdaBody(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql, bool emit = true)
    {
        sql = "";
        var originalOperation = operations[operandIndex];
        var bodyResultType = originalOperation.ResultType;
        var conditionalIndex = operandIndex;
        while (IsDecodedLambdaTransparentConversion(operations, conditionalIndex, out var conditionalChild))
            conditionalIndex = conditionalChild;
        var conditionalOperation = operations[conditionalIndex];
        if (conditionalOperation.NodeType == ExpressionType.Conditional)
        {
            if (conditionalOperation.ChildIndex is not int testIndex
                || conditionalOperation.RightChildIndex is not int whenTrueIndex
                || conditionalOperation.FalseChildIndex is not int whenFalseIndex)
                return false;
            if (!TryRenderDecodedMapLambdaBody(visitor, analysis, operations, testIndex, out var test, emit)
                || !TryRenderDecodedMapLambdaBody(visitor, analysis, operations, whenTrueIndex, out var whenTrue, emit)
                || !TryRenderDecodedMapLambdaBody(visitor, analysis, operations, whenFalseIndex, out var whenFalse, emit))
                return false;
            var caseSql = $"{visitor.Kw("case when ")}{test}{visitor.Kw(" then ")}{whenTrue}" +
                          $"{visitor.Kw(" else ")}{whenFalse}{visitor.Kw(" end")}";
            sql = visitor.Dialect.MakeCase(caseSql, TypeFacts.IsBoolean(bodyResultType), false, visitor.KeywordCase);
            return true;
        }

        if (originalOperation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && originalOperation.OperatorMethod is null
            && originalOperation.ChildIndex is int convertedIndex
            && (uint)convertedIndex < (uint)operations.Length)
        {
            if (!TryRenderDecodedMapLambdaBody(visitor, analysis, operations, convertedIndex, out var converted, emit))
                return false;
            var convertedType = operations[convertedIndex].ResultType;
            sql = TypeFacts.TryGetNumericConversion(convertedType, originalOperation.ResultType, out var numericTarget)
                ? $"{visitor.Kw("cast(")}{converted}{visitor.Kw(" as ")}{visitor.Dialect.MakeTypeName(numericTarget)})"
                : converted;
            return true;
        }

        if (originalOperation.Operand.Kind != IrOperandKind.CaptureSlot
            && originalOperation.NodeType == ExpressionType.MemberAccess
            && TryGetDecodedCapturedMemberChainSlot(analysis, operations, conditionalIndex, out var memberChainSlot))
        {
            using var captureVisitor = visitor.Clone();
            new Operand(operations[conditionalIndex].ResultType, null, null, null, memberChainSlot)
                .Emit(captureVisitor, analysis);
            sql = captureVisitor.ToString();
            return true;
        }

        var operation = originalOperation;
        if (!operation.HasConversion
            && operation.ChildIndex is int leftIndex && operation.RightChildIndex is int rightIndex)
        {
            if (operation.ResultType == typeof(bool)
                && operation.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
            {
                var leftIsNull = IsDecodedNullLiteral(operations, leftIndex);
                var rightIsNull = IsDecodedNullLiteral(operations, rightIndex);
                if (leftIsNull != rightIsNull)
                {
                    var otherIndex = leftIsNull ? rightIndex : leftIndex;
                    if (!TryRenderDecodedMapLambdaBody(visitor, analysis, operations, otherIndex, out var other, emit))
                        return false;
                    var presenceOp = operation.NodeType == ExpressionType.Equal
                        ? visitor.Kw(" is ")
                        : visitor.Kw(" is not ");
                    var presence = $"{other}{presenceOp}{visitor.Kw("null")}";
                    sql = visitor.Dialect.MakeBooleanPredicate(presence, false);
                    return true;
                }
            }
            if (operation.NodeType == ExpressionType.Add && operation.ResultType == typeof(string))
            {
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, leftIndex, out var concatLeft, emit)
                    || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, rightIndex, out var concatRight, emit))
                    return false;
                sql = $"({visitor.Dialect.MakeConcat([concatLeft, concatRight])})";
                return true;
            }
            var infix = operation.NodeType switch
            {
                ExpressionType.Add => " + ",
                ExpressionType.AddChecked => " + ",
                ExpressionType.Subtract => " - ",
                ExpressionType.SubtractChecked => " - ",
                ExpressionType.Multiply => " * ",
                ExpressionType.MultiplyChecked => " * ",
                ExpressionType.Divide => " / ",
                ExpressionType.Modulo => " % ",
                ExpressionType.Power => " ^ ",
                ExpressionType.And => " & ",
                ExpressionType.Or => " | ",
                ExpressionType.ExclusiveOr => " ^ ",
                ExpressionType.LeftShift => " << ",
                ExpressionType.RightShift => " >> ",
                ExpressionType.Equal => " = ",
                ExpressionType.NotEqual => " != ",
                ExpressionType.LessThan => " < ",
                ExpressionType.LessThanOrEqual => " <= ",
                ExpressionType.GreaterThan => " > ",
                ExpressionType.GreaterThanOrEqual => " >= ",
                ExpressionType.AndAlso => visitor.Kw(" and "),
                ExpressionType.OrElse => visitor.Kw(" or "),
                _ => null,
            };
            if (infix is not null)
            {
                if (!TryRenderDecodedMapLambdaBody(visitor, analysis, operations, leftIndex, out var left, emit)
                    || !TryRenderDecodedMapLambdaBody(visitor, analysis, operations, rightIndex, out var right, emit))
                    return false;
                sql = $"({left}{infix}{right})";
                return true;
            }
        }
        if (originalOperation.NodeType == ExpressionType.Call
            && originalOperation.HasCallReceiver
            && originalOperation.Symbol is MethodInfo nestedHigherOrder
            && IsDecodedClickHouseHigherOrderArrayMethod(nestedHigherOrder)
            && originalOperation.CallOperands is { Length: >= 2 } nestedHigherOrderArguments
            && TryRenderDecodedClickHouseHigherOrderArray(visitor, analysis, operations, nestedHigherOrder,
                nestedHigherOrderArguments, out var nestedHigherOrderSql))
        {
            sql = nestedHigherOrderSql;
            return true;
        }
        if (originalOperation.NodeType == ExpressionType.Call
            && originalOperation.Symbol is MethodInfo { DeclaringType: var nestedJoinOwner, Name: nameof(string.Join), IsStatic: true }
            && nestedJoinOwner == typeof(string)
            && TryRenderDecodedStringJoin(visitor, analysis, operations, originalOperation, out sql))
            return true;
        if (originalOperation.NodeType == ExpressionType.Call
            && !originalOperation.HasCallReceiver
            && originalOperation.Symbol is MethodInfo { DeclaringType: var concatOwner, Name: nameof(string.Concat), IsStatic: true } concatMethod
            && concatOwner == typeof(string)
            && originalOperation.CallOperands is { Length: >= 2 } concatOperands
            && concatMethod.GetParameters().Length == concatOperands.Length)
        {
            var concatParts = new string[concatOperands.Length];
            for (var i = 0; i < concatParts.Length; i++)
                if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, concatOperands[i], out concatParts[i], emit))
                    return false;
            sql = $"({visitor.Dialect.MakeConcat(concatParts)})";
            return true;
        }
        if (TypeFacts.IsTupleLike(originalOperation.ResultType)
            && TryRenderTuple(visitor, operations, originalOperation, out sql, analysis: analysis))
            return true;
        if (originalOperation.OperatorMethod is null && !originalOperation.HasConversion
            && originalOperation.NodeType == ExpressionType.Coalesce
            && !TypeFacts.IsBoolean(originalOperation.ResultType)
            && originalOperation.ChildIndex is int coalesceLeft && originalOperation.RightChildIndex is int coalesceRight)
        {
            if (!TryRenderDecodedMapLambdaBody(visitor, analysis, operations, coalesceLeft, out var coalesceLeftSql, emit)
                || !TryRenderDecodedMapLambdaBody(visitor, analysis, operations, coalesceRight, out var coalesceRightSql, emit))
                return false;
            sql = PredicateTranslator.RenderCoalesce(visitor, originalOperation.ResultType, coalesceLeftSql, coalesceRightSql);
            return true;
        }
        if (originalOperation.OperatorMethod is null && !originalOperation.HasConversion
            && (originalOperation.NodeType is ExpressionType.Not or ExpressionType.OnesComplement)
            && !TypeFacts.IsBoolean(originalOperation.ResultType)
            && originalOperation.ChildIndex is int unaryChild)
        {
            if (!TryRenderDecodedMapLambdaBody(visitor, analysis, operations, unaryChild, out var unarySql, emit))
                return false;
            sql = visitor.Dialect.MakeOnesComplement(unarySql);
            return true;
        }
        if (originalOperation.NodeType == ExpressionType.MemberAccess
            && TryRenderScalarMember(visitor, operations, originalOperation, out sql, analysis, emit))
            return true;
        if (originalOperation.NodeType == ExpressionType.Call
            && TryRenderScalarCall(visitor, operations, originalOperation, out sql, analysis, emit,
                allowDecodedProviderScalar: true))
            return true;
        return TryRenderDecodedAggregateOperand(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryRenderDecodedNullSafeComparison(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int leftIndex, int rightIndex, out string sql, bool emit = true)
    {
        sql = "";
        var distinct = method.Name == nameof(CommonFunctions.is_distinct_from);
        var leftOperandIndex = UnwrapDecodedTransparentConvert(operations, leftIndex);
        var rightOperandIndex = UnwrapDecodedTransparentConvert(operations, rightIndex);
        var leftIsNull = IsDecodedNullLiteral(operations, leftOperandIndex);
        var rightIsNull = IsDecodedNullLiteral(operations, rightOperandIndex);

        if (!leftIsNull && !rightIsNull)
        {
            var leftType = Nullable.GetUnderlyingType(operations[leftOperandIndex].ResultType)
                ?? operations[leftOperandIndex].ResultType;
            var rightType = Nullable.GetUnderlyingType(operations[rightOperandIndex].ResultType)
                ?? operations[rightOperandIndex].ResultType;
            if (leftType != rightType)
                throw new NotSupportedException(NullSafeComparisonTranslator.IncompatibleOperandsMessage);
        }

        var leftTypeInfo = ResolveDecodedParameterType(visitor, operations, rightOperandIndex, leftOperandIndex);
        var rightTypeInfo = ResolveDecodedParameterType(visitor, operations, leftOperandIndex, rightOperandIndex);

        var capability = visitor.Dialect.NullSafeComparison;
        var formName = distinct ? nameof(CommonFunctions.is_distinct_from) : nameof(CommonFunctions.is_not_distinct_from);
        if (capability is null || (distinct ? !capability.SupportsDistinct : !capability.SupportsNotDistinct))
            throw new NotSupportedException(
                $"Null-safe comparison ({formName}) is not supported by the {visitor.Dialect.GetType().Name} provider.");

        if (capability.RequiresTypedNullOperands
            && ((IsDecodedCapturedOperand(operations, leftOperandIndex) && leftTypeInfo is null)
                || (IsDecodedCapturedOperand(operations, rightOperandIndex) && rightTypeInfo is null)))
            throw new NotSupportedException(NullSafeComparisonTranslator.UnmappedNullOperandMessage);

        visitor.NeedAliasForColumn = true;

        string predicate;
        if (leftIsNull && rightIsNull)
        {
            predicate = distinct ? "1 = 0" : "1 = 1";
        }
        else if (leftIsNull || rightIsNull)
        {
            var operandIndex = leftIsNull ? rightOperandIndex : leftOperandIndex;
            var typeInfo = leftIsNull ? rightTypeInfo : leftTypeInfo;
            if (!TryRenderDecodedNullSafeOperand(visitor, analysis, operations, operandIndex, typeInfo, out var operand, emit))
                return false;
            predicate = $"({operand}{visitor.Kw(distinct ? " is not null" : " is null")})";
        }
        else if (IsDecodedNonNullableValue(operations[leftOperandIndex].ResultType)
            && IsDecodedNonNullableValue(operations[rightOperandIndex].ResultType)
            && !IsDecodedQuerySourceReference(operations, leftOperandIndex)
            && !IsDecodedQuerySourceReference(operations, rightOperandIndex))
        {
            if (!TryRenderDecodedNullSafeOperand(visitor, analysis, operations, leftOperandIndex, leftTypeInfo, out var fastLeft, emit)
                || !TryRenderDecodedNullSafeOperand(visitor, analysis, operations, rightOperandIndex, rightTypeInfo, out var fastRight, emit))
                return false;
            predicate = $"({fastLeft}{(distinct ? " <> " : " = ")}{fastRight})";
        }
        else
        {
            if (!TryRenderDecodedNullSafeOperand(visitor, analysis, operations, leftOperandIndex, leftTypeInfo, out var sqlLeft, emit)
                || !TryRenderDecodedNullSafeOperand(visitor, analysis, operations, rightOperandIndex, rightTypeInfo, out var sqlRight, emit))
                return false;
            predicate = distinct
                ? capability.RenderDistinct(sqlLeft, sqlRight)
                : capability.RenderNotDistinct(sqlLeft, sqlRight);
        }

        sql = visitor.Dialect.MakeBooleanPredicate(predicate, visitor.IsPredicateContext);
        return true;
    }

    private static bool TryRenderDecodedNullSafeOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, ParameterTypeInfo? typeInfo, out string sql, bool emit = true)
    {
        sql = "";
        if (!emit)
        {
            if (TryReadDecodedStringConstructor(operations, operandIndex, out _, out var countIndex))
                return ValidateDecodedStringConstructorCount(visitor, analysis, operations, countIndex);
            return ValidateDecodedStringConstructorCount(visitor, analysis, operations, operandIndex);
        }
        var scalar = operations[operandIndex];
        var scalarIndex = operandIndex;
        while (scalar.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && scalar.OperatorMethod is null
            && scalar.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
        {
            scalarIndex = child;
            scalar = operations[child];
        }
        if (TryRenderDecodedPositionalParameter(visitor, scalar.Operand, out sql))
            return true;
        if (scalar.Operand is { Kind: IrOperandKind.Column })
            return TryRenderDecodedString(visitor, operations, scalar, false, out sql, scalar.ResultType);
        if (scalar.Operand is { Kind: IrOperandKind.CaptureSlot })
            return TryRenderDecodedScalarCaptureParameter(visitor, analysis, operations, scalarIndex, out sql, typeInfo);
        if (TryRenderDecodedInfixOperand(visitor, analysis, operations, scalar, out sql))
            return true;
        return TryRenderDecodedScalarOperand(visitor, analysis, operations, operandIndex, out sql)
            || TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);
    }

    private static int UnwrapDecodedTransparentConvert(IrOperation[] operations, int operandIndex)
    {
        while (operations[operandIndex].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operations[operandIndex].OperatorMethod is null
            && operations[operandIndex].ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operandIndex = child;
        return operandIndex;
    }

    private static int UnwrapDecodedNullableValue(IrOperation[] operations, int operandIndex)
    {
        while (operations[operandIndex].NodeType == ExpressionType.MemberAccess
            && operations[operandIndex].Symbol is PropertyInfo { DeclaringType: var owner } property
            && owner is not null && Nullable.GetUnderlyingType(owner) is not null
            && property.Name == nameof(Nullable<int>.Value)
            && operations[operandIndex].ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operandIndex = child;
        return operandIndex;
    }

    private static ParameterTypeInfo? ResolveDecodedParameterType(BaseExpressionVisitor visitor,
        IrOperation[] operations, int dbOperandIndex, int capturedOperandIndex)
    {
        var dbOperation = operations[UnwrapDecodedTransparentConvert(operations, dbOperandIndex)];
        var capturedOperation = operations[UnwrapDecodedTransparentConvert(operations, capturedOperandIndex)];
        var member = dbOperation.Operand is { Kind: IrOperandKind.Column, Member: PropertyInfo columnMember }
            ? columnMember
            : dbOperation.NodeType == ExpressionType.MemberAccess
                && dbOperation.Symbol is PropertyInfo memberProperty
                && dbOperation.ChildIndex is not null
                ? memberProperty
                : null;
        return MemberTranslator.ResolveParameterType(visitor, member, capturedOperation.ResultType);
    }

    private static bool IsDecodedCapturedOperand(IrOperation[] operations, int operandIndex)
        => operations[operandIndex].Operand.Kind != IrOperandKind.Literal
            && !IsDecodedQuerySourceReference(operations, operandIndex);

    private static bool IsDecodedNonNullableValue(Type type)
        => type.IsValueType && Nullable.GetUnderlyingType(type) is null;

    private static bool IsDecodedQuerySourceReference(IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        if (operation.Operand.Kind is IrOperandKind.Column or IrOperandKind.EntitySource or IrOperandKind.NavigationAlias)
            return true;
        if (operation.ChildIndex is int child && IsDecodedQuerySourceReference(operations, child))
            return true;
        if (operation.RightChildIndex is int right && IsDecodedQuerySourceReference(operations, right))
            return true;
        if (operation.FalseChildIndex is int whenFalse && IsDecodedQuerySourceReference(operations, whenFalse))
            return true;
        if (operation.CallOperands is { } callOperands)
            foreach (var argument in callOperands)
                if (IsDecodedQuerySourceReference(operations, argument))
                    return true;
        if (operation.ConstructorOperands is { } constructorOperands)
            foreach (var argument in constructorOperands)
                if (IsDecodedQuerySourceReference(operations, argument))
                    return true;
        if (operation.ArrayElements is { } elements)
            foreach (var element in elements)
                if (IsDecodedQuerySourceReference(operations, element))
                    return true;
        return operation.LookupKeyIndex is int key && IsDecodedQuerySourceReference(operations, key);
    }

    private static bool IsDecodedNullLiteral(IrOperation[] operations, int operandIndex)
    {
        if ((uint)operandIndex >= (uint)operations.Length)
            return false;
        var operation = operations[operandIndex];
        if (operation.NodeType == ExpressionType.Constant
            && operation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: null })
            return true;
        return operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length
            && (!operation.ResultType.IsValueType || Nullable.GetUnderlyingType(operation.ResultType) is not null)
            && IsDecodedNullLiteral(operations, child);
    }

    private static bool IsDecodedClickHouseHigherOrderArrayMethod(MethodInfo method)
        => method.DeclaringType == typeof(ClickHouseFunctions)
            && method.Name is nameof(ClickHouseFunctions.array_map) or nameof(ClickHouseFunctions.array_filter)
                or nameof(ClickHouseFunctions.array_exists) or nameof(ClickHouseFunctions.array_all)
                or nameof(ClickHouseFunctions.array_count) or nameof(ClickHouseFunctions.array_first)
                or nameof(ClickHouseFunctions.array_first_index) or nameof(ClickHouseFunctions.array_last)
                or nameof(ClickHouseFunctions.array_last_index) or nameof(ClickHouseFunctions.array_fill)
                or nameof(ClickHouseFunctions.array_reverse_fill) or nameof(ClickHouseFunctions.array_split)
                or nameof(ClickHouseFunctions.array_reverse_split) or nameof(ClickHouseFunctions.array_fold);

    private static bool TryRenderDecodedClickHouseHigherOrderArray(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql, bool validateOnly = false)
    {
        sql = "";
        if (!IsDecodedClickHouseHigherOrderArrayMethod(method) || callOperands.Length < 3)
            return false;
        var lambdaIndex = callOperands[1];
        var lambdaOperation = operations[lambdaIndex];
        if (lambdaOperation.NodeType == ExpressionType.Quote
            && lambdaOperation.ChildIndex is int quoted
            && (uint)quoted < (uint)operations.Length)
        {
            lambdaIndex = quoted;
            lambdaOperation = operations[quoted];
        }
        if (lambdaOperation.NodeType != ExpressionType.Lambda
            || lambdaOperation.ChildIndex is not int bodyIndex
            || (uint)bodyIndex >= (uint)operations.Length)
            return false;
        var declarations = lambdaOperation.LambdaParameters;
        if (declarations is null)
            return false;

        if (method.Name == nameof(ClickHouseFunctions.array_fold))
        {
            if (callOperands.Length != 4 || declarations.Length != 2)
                return false;
            if (lambdaOperation.ParameterTypes is { Length: var foldParameterCount } && foldParameterCount != 2)
                return false;
            if (!CanRenderDecodedHigherOrderArrayBody(operations, bodyIndex))
                return false;
            if (validateOnly)
                return true;
            var accumulatorName = IdentifierOrEmpty(declarations[0].Name, "acc");
            var itemName = IdentifierOrEmpty(declarations[1].Name, "x");
            ResolveDecodedLambdaParameterNames(operations, bodyIndex, new Dictionary<int, string>
            {
                [declarations[0].Id] = accumulatorName,
                [declarations[1].Id] = itemName,
            });
            if (!TryRenderDecodedLambdaBody(visitor, analysis, operations, bodyIndex, out var foldBody)
                || !TryRenderDecodedClickHouseArrayArgument(visitor, analysis, operations, callOperands[2], out var foldArray))
                return false;
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, callOperands[3], out var foldAccumulator))
                return false;
            var accumulatorType = ArraySqlTranslator.DeclaredTypeName(visitor.Dialect, method.ReturnType);
            var foldCall = $"arrayFold(({accumulatorName}, {itemName}) -> {foldBody}, {foldArray}, cast({foldAccumulator} as {accumulatorType}))";
            var processedFold = visitor.Dialect.MakeArrayFunction(method.Name, foldCall);
            sql = visitor.Dialect.MakeArrayResult(method.Name, processedFold, method.ReturnType);
            return true;
        }

        var sqlName = method.Name switch
        {
            nameof(ClickHouseFunctions.array_map) => "arrayMap",
            nameof(ClickHouseFunctions.array_filter) => "arrayFilter",
            nameof(ClickHouseFunctions.array_exists) => "arrayExists",
            nameof(ClickHouseFunctions.array_all) => "arrayAll",
            nameof(ClickHouseFunctions.array_count) => "arrayCount",
            nameof(ClickHouseFunctions.array_first) => "arrayFirst",
            nameof(ClickHouseFunctions.array_first_index) => "arrayFirstIndex",
            nameof(ClickHouseFunctions.array_last) => "arrayLast",
            nameof(ClickHouseFunctions.array_last_index) => "arrayLastIndex",
            nameof(ClickHouseFunctions.array_fill) => "arrayFill",
            nameof(ClickHouseFunctions.array_reverse_fill) => "arrayReverseFill",
            nameof(ClickHouseFunctions.array_split) => "arraySplit",
            nameof(ClickHouseFunctions.array_reverse_split) => "arrayReverseSplit",
            _ => null,
        };
        if (sqlName is null)
            return false;
        var arrayCount = callOperands.Length - 2;
        if (declarations.Length != arrayCount)
            return false;
        if (lambdaOperation.ParameterTypes is { Length: var parameterCount } && parameterCount != arrayCount)
            return false;
        if (!CanRenderDecodedHigherOrderArrayBody(operations, bodyIndex))
            return false;
        if (validateOnly)
            return true;
        var lambdaNames = new string[declarations.Length];
        var parameterNames = new Dictionary<int, string>(declarations.Length);
        for (var i = 0; i < declarations.Length; i++)
        {
            var name = IdentifierOrEmpty(declarations[i].Name, ArraySqlTranslator.FallbackLambdaName(i));
            lambdaNames[i] = name;
            parameterNames[declarations[i].Id] = name;
        }
        ResolveDecodedLambdaParameterNames(operations, bodyIndex, parameterNames);
        if (!TryRenderDecodedLambdaBody(visitor, analysis, operations, bodyIndex, out var body))
            return false;
        var lambdaSql = lambdaNames.Length == 1
            ? $"{lambdaNames[0]} -> {body}"
            : $"({string.Join(", ", lambdaNames)}) -> {body}";
        var builder = new System.Text.StringBuilder();
        builder.Append(sqlName).Append('(').Append(lambdaSql);
        for (var i = 2; i < callOperands.Length; i++)
        {
            if (!TryRenderDecodedClickHouseArrayArgument(visitor, analysis, operations, callOperands[i], out var array))
                return false;
            builder.Append(", ").Append(array);
        }
        builder.Append(')');
        var call = builder.ToString();
        var processed = visitor.Dialect.MakeArrayFunction(sqlName, call);
        sql = visitor.Dialect.MakeArrayResult(method.Name, processed, method.ReturnType);
        return true;

        static string IdentifierOrEmpty(string? name, string fallback)
            => string.IsNullOrEmpty(name) ? fallback : name!;
    }

    private static bool CanRenderDecodedHigherOrderArrayBody(IrOperation[] operations, int rootIndex)
    {
        var pending = new Stack<int>();
        var visited = new HashSet<int>();
        pending.Push(rootIndex);
        while (pending.Count > 0)
        {
            var index = pending.Pop();
            if ((uint)index >= (uint)operations.Length || !visited.Add(index))
                continue;
            var operation = operations[index];
            if (operation.NodeType is ExpressionType.Conditional or ExpressionType.Switch)
                return false;
            if (operation.NodeType == ExpressionType.MemberAccess && IsDecodedLambdaParameterMemberAccess(operations, index))
                return false;
            if (operation.ChildIndex is int child)
                pending.Push(child);
            if (operation.RightChildIndex is int right)
                pending.Push(right);
            if (operation.FalseChildIndex is int whenFalse)
                pending.Push(whenFalse);
            if (operation.LookupKeyIndex is int lookup)
                pending.Push(lookup);
            if (operation.CallOperands is { } callOperands)
                foreach (var operand in callOperands)
                    pending.Push(operand);
            if (operation.ConstructorOperands is { } constructorOperands)
                foreach (var operand in constructorOperands)
                    pending.Push(operand);
            if (operation.ArrayElements is { } elements)
                foreach (var element in elements)
                    pending.Push(element);
        }
        return true;
    }

    private static bool IsDecodedLambdaParameterMemberAccess(IrOperation[] operations, int memberIndex)
    {
        if (operations[memberIndex].ChildIndex is not int receiver)
            return false;
        while ((uint)receiver < (uint)operations.Length
            && operations[receiver].NodeType == ExpressionType.MemberAccess)
        {
            if (operations[receiver].ChildIndex is not int next)
                return false;
            receiver = next;
        }
        return receiver >= 0 && (uint)receiver < (uint)operations.Length
            && operations[receiver].Operand is { Kind: IrOperandKind.LambdaParameter };
    }

    private static bool TryRenderDecodedClickHouseMap(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        if (method.Name == nameof(ClickHouseFunctions.map))
            return TryRenderDecodedClickHouseMapConstructor(visitor, analysis, operations, method, callOperands, out sql);
        if (method.Name == nameof(ClickHouseFunctions.map_sort))
            return TryRenderDecodedClickHouseMapSort(visitor, analysis, operations, method, callOperands, out sql);
        if (method.Name is nameof(ClickHouseFunctions.map_filter) or nameof(ClickHouseFunctions.map_apply)
            or nameof(ClickHouseFunctions.map_all) or nameof(ClickHouseFunctions.map_exists))
            return TryRenderDecodedClickHouseMapLambda(visitor, analysis, operations, method, callOperands, out sql);
        if (method.Name == nameof(ClickHouseFunctions.map_concat))
        {
            var parameters = method.GetParameters();
            if (callOperands.Length != parameters.Length + 1
                || visitor.Dialect.ScalarFunctions is not { } scalars)
                return false;
            var arrayOperation = operations[callOperands[1]];
            if (arrayOperation.NodeType != ExpressionType.NewArrayInit || arrayOperation.ArrayElements is not { } elements)
                throw new NotSupportedException("The array arguments must be inline expressions, not a captured array.");
            var rendered = new string[elements.Length];
            for (var i = 0; i < elements.Length; i++)
            {
                if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, elements[i], out rendered[i]))
                    return false;
            }
            sql = scalars.Render(method.Name, rendered);
            return true;
        }
        if (IsDecodedClickHouseMapMember(method.Name))
            return TryRenderDecodedClickHouseMapMember(visitor, analysis, operations, method, callOperands, out sql);
        return TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql);
    }

    private static void ValidateDecodedClickHouseTupleMember(MethodInfo method, string name)
    {
        var components = method.GetGenericArguments();
        if (name == nameof(ClickHouseFunctions.tuple_to_name_value_pairs))
        {
            for (var i = 1; i < components.Length; i++)
            {
                if (components[i] != components[0])
                    throw new NotSupportedException(
                        $"The tuple_to_name_value_pairs function is refused for the tuple {method.ReturnType}: " +
                        "the server requires every tuple element to have just one type (a heterogeneous tuple " +
                        "raises ILLEGAL_TYPE_OF_ARGUMENT), and there is no typed common-supertype CLR pair to " +
                        "declare. Use the same declared element type for every component.");
            }
            return;
        }
        if (name == nameof(ClickHouseFunctions.tuple_hamming_distance))
        {
            foreach (var component in components)
            {
                if (Nullable.GetUnderlyingType(component) is not null)
                    throw new NotSupportedException(
                        $"The {name} function is refused for the component type {component.Name}: the server " +
                        "returns a Nullable result when any component is NULL, and the declared non-nullable " +
                        "CLR result cannot represent it (toInt64(NULL) would silently become 0).");
            }
            return;
        }
        if (name is nameof(ClickHouseFunctions.tuple_plus) or nameof(ClickHouseFunctions.tuple_minus)
            or nameof(ClickHouseFunctions.tuple_multiply) or nameof(ClickHouseFunctions.tuple_divide)
            or nameof(ClickHouseFunctions.dot_product))
        {
            foreach (var component in components)
            {
                var leaf = Nullable.GetUnderlyingType(component) ?? component;
                if (name == nameof(ClickHouseFunctions.dot_product)
                    && Nullable.GetUnderlyingType(component) is not null)
                    throw new NotSupportedException(
                        $"The {name} function is refused for the component type {component.Name}: the server " +
                        "returns a Nullable result when any component is NULL, and the declared non-nullable " +
                        "CLR result cannot represent it (toInt64(NULL) would silently become 0).");
                if (leaf == typeof(byte) || leaf == typeof(sbyte) || leaf == typeof(short)
                    || leaf == typeof(ushort) || leaf == typeof(int) || leaf == typeof(uint)
                    || leaf == typeof(long) || leaf == typeof(ulong) || leaf == typeof(float)
                    || leaf == typeof(double))
                    continue;
                throw new NotSupportedException(
                    $"The {name} function is refused for the component type {component.Name}: ClickHouse " +
                    "defines the element-wise arithmetic only for numeric components, and a decimal " +
                    "component would lose precision in the declared integer/floating-point tuple.");
            }
        }
    }

    private static bool TryRenderDecodedClickHouseTupleOperand(BaseExpressionVisitor visitor,
        QueryAnalysis analysis, IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var operation = operations[operandIndex];
        if (TypeFacts.IsTupleLike(operation.ResultType)
            && TryRenderTuple(visitor, operations, operation, out sql, analysis: analysis))
            return true;
        return TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryRenderDecodedClickHouseTuple(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars)
            return false;
        if (method.Name == nameof(ClickHouseFunctions.flatten_tuple))
        {
            if (!TryRenderDecodedClickHouseTupleOperand(visitor, analysis, operations, callOperands[1], out var operand))
                return false;
            var resultType = ClickHouseNativeFunctionTranslator.MakeDeclaredTypeName(visitor.Dialect, method.ReturnType);
            var operation = operations[callOperands[1]];
            var directConstructor = operation.NodeType == ExpressionType.New && TypeFacts.IsTupleLike(operation.ResultType)
                || operation.NodeType == ExpressionType.Call && !operation.HasCallReceiver
                    && operation.Symbol is MethodInfo { DeclaringType: var owner, Name: nameof(Tuple.Create) }
                    && owner == typeof(Tuple);
            if (directConstructor)
            {
                var field = 0;
                var namedInput = ClickHouseNativeFunctionTranslator.MakeNamedNestedTupleType(
                    visitor.Dialect, operation.ResultType, ref field);
                sql = $"cast(flattenTuple(cast({operand} as {namedInput})) as {resultType})";
            }
            else
            {
                sql = $"cast(flattenTuple({operand}) as {resultType})";
            }
            return true;
        }
        var rendered = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            if (!TryRenderDecodedClickHouseTupleOperand(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                return false;
        }
        var call = scalars.Render(method.Name, rendered);
        sql = $"cast({call} as {ClickHouseNativeFunctionTranslator.MakeDeclaredTypeName(visitor.Dialect, method.ReturnType)})";
        return true;
    }

    private static bool TryRenderDecodedClickHouseArraySet(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        if (method.Name is nameof(ClickHouseFunctions.array_flatten) or nameof(ClickHouseFunctions.array_uniq))
        {
            if (callOperands.Length != 2 || visitor.Dialect.ScalarFunctions is not { } singleScalars
                || !TryRenderDecodedClickHouseArrayArgument(visitor, analysis, operations, callOperands[1], out var array))
                return false;
            sql = singleScalars.Render(method.Name, [array]);
            return true;
        }
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars)
            return false;
        var arrayOperation = operations[callOperands[1]];
        if (arrayOperation.NodeType != ExpressionType.NewArrayInit || arrayOperation.ArrayElements is not { } elements)
            throw new NotSupportedException("The array arguments must be inline expressions, not a captured array.");
        if (method.Name == nameof(ClickHouseFunctions.array_except) && elements.Length != 2)
            throw new NotSupportedException(
                $"The {method.Name} function is not supported by this provider with {elements.Length} array argument(s): " +
                "ClickHouse's arrayExcept takes exactly two arrays.");
        var rendered = new string[elements.Length];
        for (var i = 0; i < elements.Length; i++)
        {
            if (!TryRenderDecodedClickHouseArrayArgument(visitor, analysis, operations, elements[i], out rendered[i]))
                return false;
        }
        sql = scalars.Render(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedClickHouseBitmapMap(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        if (method.Name != nameof(ClickHouseFunctions.sum_map_filtered))
            return TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql);
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars
            || !TryRenderDecodedClickHouseArrayArgument(visitor, analysis, operations, callOperands[1], out var keys)
            || !TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[2], out var key)
            || !TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[3], out var value))
            return false;
        sql = scalars.Render(method.Name, [keys, key, value]);
        return true;
    }

    private static bool TryReadDecodedConstantLiteral(IrOperation[] operations, int operandIndex, out object? literal)
    {
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.NodeType == ExpressionType.Constant
            && operation.Operand is { Kind: IrOperandKind.Literal })
        {
            literal = operation.Operand.LiteralValue;
            return true;
        }
        literal = null;
        return false;
    }

    private static void ValidateDecodedClickHouseConversion(IrOperation[] operations, MethodInfo method,
        int[] callOperands)
    {
        var name = method.Name;
        var maxScale = name switch
        {
            nameof(ClickHouseFunctions.to_decimal32) or nameof(ClickHouseFunctions.to_decimal32_or_null)
                or nameof(ClickHouseFunctions.to_decimal32_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_decimal32)
                or nameof(ClickHouseFunctions.accurate_cast_decimal32_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_decimal32_or_default) => 9,
            nameof(ClickHouseFunctions.to_decimal64) or nameof(ClickHouseFunctions.to_decimal64_or_null)
                or nameof(ClickHouseFunctions.to_decimal64_or_default)
                or nameof(ClickHouseFunctions.accurate_cast_decimal64)
                or nameof(ClickHouseFunctions.accurate_cast_decimal64_or_null)
                or nameof(ClickHouseFunctions.accurate_cast_decimal64_or_default) => 18,
            _ => -1
        };
        if (maxScale >= 0)
        {
            if (callOperands.Length < 3
                || !TryReadDecodedConstantLiteral(operations, callOperands[2], out var scaleLiteral)
                || scaleLiteral is not int scale
                || scale is < 0 || scale > maxScale)
                throw new NotSupportedException(
                    $"The {name} scale must be a compile-time constant in 0..{maxScale}: the vendor target " +
                    "type is chosen by the scale, so a runtime scale cannot declare the result shape.");
        }
        if (name == nameof(ClickHouseFunctions.to_fixed_string))
        {
            if (callOperands.Length < 3
                || !TryReadDecodedConstantLiteral(operations, callOperands[2], out var lengthLiteral)
                || lengthLiteral is not (byte or int))
                throw new NotSupportedException(
                    "The to_fixed_string length must be a compile-time constant: ClickHouse rejects a column " +
                    "or parameter in that position with ILLEGAL_COLUMN.");
            var length = Convert.ToInt32(lengthLiteral, CultureInfo.InvariantCulture);
            if (length is < 1 or > 255)
                throw new NotSupportedException(
                    $"The to_fixed_string length must be 1..255: ClickHouse rejects FixedString({length}) with " +
                    "ARGUMENT_OUT_OF_BOUND (the size must be positive).");
        }
        if (name is nameof(ClickHouseFunctions.to_int8_or_default) or nameof(ClickHouseFunctions.to_uint16_or_default)
            && callOperands.Length == 3
            && TryReadDecodedConstantLiteral(operations, callOperands[2], out var defaultLiteral))
        {
            var (min, max, target) = name == nameof(ClickHouseFunctions.to_int8_or_default)
                ? (-128L, 127L, "Int8")
                : (0L, 65535L, "UInt16");
            var value = Convert.ToInt64(defaultLiteral, CultureInfo.InvariantCulture);
            if (value < min || value > max)
                throw new NotSupportedException(
                    $"The {name} default must fit the vendor {target} target ({min}..{max}): a constant outside " +
                    "that range would be narrowed by the server before it becomes the default.");
        }
    }

    private static void ValidateDecodedClickHouseNow64Scale(IrOperation[] operations, int operandIndex)
    {
        var operation = operations[operandIndex];
        if (operation.NodeType != ExpressionType.Constant
            || operation.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: int value })
            throw new NotSupportedException(
                "The now64 scale must be a compile-time constant so the result precision is known: a " +
                "DateTime64(8)/DateTime64(9) result carries sub-100 ns digits System.DateTime cannot represent.");
        if (value is < 0 or > 7)
            throw new NotSupportedException(
                $"The now64 function is refused for scale {value}: the scale must be 0..7, because scale " +
                "8/9 carries sub-100 ns digits that System.DateTime cannot represent (100 ns tick resolution).");
    }

    private static bool TryRenderDecodedClickHouseDateTime(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        if (method.Name != nameof(ClickHouseFunctions.to_start_of_interval))
            return TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql);
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars)
            return false;
        if (operations[callOperands[3]] is not
                { NodeType: ExpressionType.Constant, Operand: { Kind: IrOperandKind.Literal, LiteralValue: string unit } }
            || !ClickHouseIntervalUnits.TryGetKeyword(unit, out var keyword))
            throw new NotSupportedException(
                "The to_start_of_interval unit must be a compile-time string literal naming second, " +
                "minute, hour, day, week, month, quarter or year; ClickHouse rejects sub-second units " +
                "for a DateTime argument.");
        var rendered = new string[parameters.Length];
        if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[1], out rendered[0])
            || !TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[2], out rendered[1]))
            return false;
        rendered[2] = keyword;
        if (parameters.Length == 4
            && !TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[4], out rendered[3]))
            return false;
        sql = scalars.Render(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedClickHouseRounding(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        if (method.Name != nameof(ClickHouseFunctions.round_down))
            return TryRenderDecodedClickHouseScalarCall(visitor, analysis, operations, method, callOperands, out sql);
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars
            || !TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[1], out var value)
            || !TryRenderDecodedClickHouseRoundingBounds(visitor, analysis, operations, callOperands[2], out var bounds))
            return false;
        sql = scalars.Render(method.Name, [value, bounds]);
        return true;
    }

    private static bool TryRenderDecodedClickHouseRoundingBounds(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        var operation = operations[operandIndex];
        if (operation.NodeType == ExpressionType.NewArrayInit && operation.ArrayElements is { } elements)
        {
            var values = new double[elements.Length];
            for (var i = 0; i < elements.Length; i++)
            {
                var element = operations[elements[i]];
                while (element.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                    && element.OperatorMethod is null
                    && element.ChildIndex is int child
                    && (uint)child < (uint)operations.Length)
                    element = operations[child];
                if (element.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: var literal }
                    || literal is null)
                    return false;
                switch (literal)
                {
                    case double d: values[i] = d; break;
                    case float f: values[i] = f; break;
                    case int n: values[i] = n; break;
                    case long l: values[i] = l; break;
                    case short s: values[i] = s; break;
                    case byte b: values[i] = b; break;
                    case sbyte sb: values[i] = sb; break;
                    case ushort us: values[i] = us; break;
                    case uint ui: values[i] = ui; break;
                    case ulong ul: values[i] = ul; break;
                    case decimal m: values[i] = (double)m; break;
                    default: return false;
                }
            }
            using var target = visitor.Clone();
            target.EmitPreparedFoldedParameter(values, stable: false, source: null);
            sql = target.ToString();
            return true;
        }
        if (TryRenderDecodedArrayParameter(visitor, analysis, operations, operandIndex, out sql))
            return true;
        if (operation.Operand is { Kind: IrOperandKind.Column })
            return TryRenderDecodedString(visitor, operations, operation, false, out sql, operation.ResultType);
        sql = "";
        return false;
    }

    private static bool TryRenderDecodedClickHouseScalarCall(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars)
            return false;
        var count = parameters.Length;
        while (count > 1 && parameters[count - 1].HasDefaultValue
            && operations[callOperands[count]] is
                { NodeType: ExpressionType.Constant, Operand: { Kind: IrOperandKind.Literal, LiteralValue: null } })
            count--;
        var rendered = new string[count];
        for (var i = 0; i < count; i++)
        {
            if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                return false;
        }
        sql = scalars.Render(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedClickHouseUrlIp(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars)
            return false;
        var rendered = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                return false;
        }
        sql = scalars.Render(method.Name, rendered);
        return true;
    }

    private static bool TryRenderDecodedClickHouseBit(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        var parameters = method.GetParameters();
        if (callOperands.Length != parameters.Length + 1
            || visitor.Dialect.ScalarFunctions is not { } scalars)
            return false;

        if (method.Name is nameof(ClickHouseFunctions.bit_test_all) or nameof(ClickHouseFunctions.bit_test_any))
        {
            var positionsOperation = operations[callOperands[2]];
            if (positionsOperation.NodeType != ExpressionType.NewArrayInit
                || positionsOperation.ArrayElements is not { } elements)
                throw new NotSupportedException(
                    $"The {method.Name} bit positions must be inline constants, not a captured array.");
            if (elements.Length == 0)
                throw new NotSupportedException(
                    $"The {method.Name} function requires at least one bit position: ClickHouse rejects the " +
                    "value-only call with TOO_FEW_ARGUMENTS_FOR_FUNCTION.");
            var renderedPositions = new string[elements.Length + 1];
            if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[1], out renderedPositions[0]))
                return false;
            for (var i = 0; i < elements.Length; i++)
            {
                if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, elements[i], out renderedPositions[i + 1]))
                    return false;
            }
            sql = scalars.Render(method.Name, renderedPositions);
            return true;
        }

        var rendered = new string[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            if (!TryRenderDecodedClickHouseScalarOperand(visitor, analysis, operations, callOperands[i + 1], out rendered[i]))
                return false;
        }

        var name = method.Name;
        if (name is nameof(ClickHouseFunctions.bit_and) or nameof(ClickHouseFunctions.bit_or)
            or nameof(ClickHouseFunctions.bit_xor))
        {
            for (var i = 0; i < rendered.Length; i++)
                rendered[i] = $"toUInt64({rendered[i]})";
        }
        else if (name == nameof(ClickHouseFunctions.bit_count))
        {
            rendered[0] = $"toUInt64({rendered[0]})";
        }
        else if (name == nameof(ClickHouseFunctions.bit_hamming_distance)
            && parameters[0].ParameterType != typeof(string))
        {
            rendered[0] = $"toUInt64({rendered[0]})";
            rendered[1] = $"toUInt64({rendered[1]})";
        }

        sql = scalars.Render(name, rendered);
        if ((name is nameof(ClickHouseFunctions.bit_not)
                or nameof(ClickHouseFunctions.bit_shift_left)
                or nameof(ClickHouseFunctions.bit_shift_right)
                or nameof(ClickHouseFunctions.bit_rotate_left)
                or nameof(ClickHouseFunctions.bit_rotate_right))
            && Nullable.GetUnderlyingType(parameters[0].ParameterType) == typeof(ushort))
            sql = $"toInt32({sql})";
        return true;
    }

    private static bool TryRenderDecodedClickHouseScalarOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        if (operations[operandIndex].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && TryRenderDecodedNumericConversion(visitor, analysis, operations, operandIndex, out sql))
            return true;
        return TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryRenderDecodedClickHouseDateConversion(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, MethodInfo method, int[] callOperands, out string sql)
    {
        sql = "";
        if (visitor.Dialect.DateConversion is not { } dateConversion || callOperands.Length != 2)
            return false;
        if (!TryRenderDecodedClickHouseDateOperand(visitor, analysis, operations, callOperands[1], out var argument))
            return false;
        var part = method.Name switch
        {
            nameof(ClickHouseFunctions.to_year) => "year",
            nameof(ClickHouseFunctions.to_quarter) => "quarter",
            nameof(ClickHouseFunctions.to_month) => "month",
            nameof(ClickHouseFunctions.to_day_of_month) => "day",
            nameof(ClickHouseFunctions.to_day_of_year) => "doy",
            nameof(ClickHouseFunctions.to_hour) => "hour",
            nameof(ClickHouseFunctions.to_minute) => "minute",
            nameof(ClickHouseFunctions.to_second) => "second",
            _ => null
        };
        if (part is not null)
        {
            sql = visitor.Dialect.MakeDatePart(part, argument);
            return true;
        }
        if (method.Name is nameof(ClickHouseFunctions.to_date) or nameof(ClickHouseFunctions.to_date_time)
            or nameof(ClickHouseFunctions.to_date32) or nameof(ClickHouseFunctions.to_day_of_week)
            or nameof(ClickHouseFunctions.to_start_of_year) or nameof(ClickHouseFunctions.to_start_of_quarter)
            or nameof(ClickHouseFunctions.to_start_of_month) or nameof(ClickHouseFunctions.to_start_of_week)
            or nameof(ClickHouseFunctions.to_start_of_day) or nameof(ClickHouseFunctions.to_start_of_hour)
            or nameof(ClickHouseFunctions.to_start_of_minute) or nameof(ClickHouseFunctions.to_start_of_second)
            or nameof(ClickHouseFunctions.to_monday) or nameof(ClickHouseFunctions.to_yyyymm)
            or nameof(ClickHouseFunctions.to_yyyymmdd) or nameof(ClickHouseFunctions.to_unix_timestamp))
        {
            sql = dateConversion.Render(method.Name, [argument]);
            return true;
        }
        return false;
    }

    private static bool TryRenderDecodedClickHouseDateOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        if (operations[operandIndex].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
        {
            if (TryRenderDecodedNumericConversion(visitor, analysis, operations, operandIndex, out sql))
                return true;
            var conversion = operations[operandIndex];
            if (conversion.OperatorMethod is null && !conversion.HasConversion
                && conversion.ChildIndex is int child
                && (uint)child < (uint)operations.Length
                && operations[child].Operand is { Kind: IrOperandKind.Literal, LiteralValue: null }
                && TryRenderDecodedAggregateOperand(visitor, analysis, operations, child, out sql))
                return true;
            return false;
        }
        return TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out sql);
    }

    private static bool TryDecodeWindowFrame(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation operand, out WindowFrame? frame)
    {
        frame = null;
        if (operand.Operand is { Kind: IrOperandKind.Literal, LiteralValue: null or WindowFrame })
        {
            frame = operand.Operand.LiteralValue as WindowFrame;
            return true;
        }
        if (operand.Symbol is PropertyInfo { DeclaringType: var owner } property && owner == typeof(WindowFrame)
            && operand.Operand.Kind == IrOperandKind.StaticMember)
        {
            frame = property.Name switch
            {
                nameof(WindowFrame.RowsUnboundedPrecedingToCurrentRow) => WindowFrame.RowsUnboundedPrecedingToCurrentRow,
                nameof(WindowFrame.RangeUnboundedPrecedingToCurrentRow) => WindowFrame.RangeUnboundedPrecedingToCurrentRow,
                _ => null,
            };
            return frame is not null;
        }
        if (operand.Symbol is not MethodInfo { DeclaringType: var factory } method
            || factory != typeof(WindowFrame) || operand.CallOperands is not [var first, var second])
            return false;
        if (operand.HasCallReceiver)
        {
            if (method.Name != nameof(WindowFrame.WithExclusion)
                || !TryReadDecodedCapturedWindowValue(visitor, analysis, operations, operations[second],
                    typeof(WindowFrameExclusion), out var exclusionValue)
                || exclusionValue is not WindowFrameExclusion exclusion
                || !TryDecodeWindowFrame(visitor, analysis, operations, operations[first], out var inner) || inner is null)
                return false;
            frame = inner.WithExclusion(exclusion);
            return true;
        }
        if (TryReadDecodedWindowInt(visitor, analysis, operations, first, out var preceding)
            && TryReadDecodedWindowInt(visitor, analysis, operations, second, out var following))
        {
            frame = method.Name switch
            {
                nameof(WindowFrame.Rows) => WindowFrame.Rows(preceding, following),
                nameof(WindowFrame.Groups) => WindowFrame.Groups(preceding, following),
                _ => null,
            };
            return frame is not null;
        }
        if (!TryDecodeWindowBound(visitor, analysis, operations, operations[first], out var start)
            || !TryDecodeWindowBound(visitor, analysis, operations, operations[second], out var end))
            return false;
        frame = method.Name switch
        {
            nameof(WindowFrame.Rows) => WindowFrame.Rows(start!, end!),
            nameof(WindowFrame.Range) => WindowFrame.Range(start!, end!),
            nameof(WindowFrame.Groups) => WindowFrame.Groups(start!, end!),
            _ => null,
        };
        return frame is not null;
    }

    private static bool TryReadDecodedWindowInt(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out int value)
    {
        var operation = operations[operandIndex];
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: int literal })
        {
            value = literal;
            return true;
        }
        if (operation.Operand is not { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            || (uint)slot >= (uint)analysis.Captures.Length
            || (uint)slot >= (uint)analysis.SlotSources.Length
            || analysis.Captures[slot].ValueType != typeof(int))
        {
            value = 0;
            return false;
        }
        var cache = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
        if (cache.ReadSlot(analysis, slot, visitor.QueryProvider) is int capturedValue)
        {
            value = capturedValue;
            return true;
        }
        value = 0;
        return false;
    }

    private static bool TryReadDecodedCapturedWindowValue(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation operation, Type expectedType, out object? value)
    {
        while (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int child
            && (uint)child < (uint)operations.Length)
            operation = operations[child];
        if (operation.Operand is { Kind: IrOperandKind.Literal, LiteralValue: { } literal }
            && expectedType.IsInstanceOfType(literal))
        {
            value = literal;
            return true;
        }
        if (operation.Operand is { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            && (uint)slot < (uint)analysis.Captures.Length
            && (uint)slot < (uint)analysis.SlotSources.Length
            && analysis.Captures[slot].ValueType == expectedType)
        {
            var cache = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
            var captured = cache.ReadSlot(analysis, slot, visitor.QueryProvider);
            if (expectedType.IsInstanceOfType(captured))
            {
                value = captured;
                return true;
            }
        }
        value = null;
        return false;
    }

    private static bool TryRenderCapturedWindowSpecification(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation call, out string sql)
    {
        sql = "";
        if (call.Symbol is not MethodInfo { Name: nameof(WindowFunction<int>.Over) } method
            || !call.HasCallReceiver || call.CallOperands is not { Length: > 1 } over)
            return false;
        var parameters = method.GetParameters();
        if (parameters.Length != over.Length - 1)
            return false;
        for (var i = 0; i < parameters.Length; i++)
        {
            var parameter = parameters[i];
            var named = parameter.Name == "windowName";
            if (!named && parameter.ParameterType != typeof(WindowFrame))
                continue;
            var index = over[i + 1];
            var original = operations[index];
            if (!TryGetCaptureSlot(operations, index, out var slot) || (uint)slot >= (uint)analysis.Captures.Length
                || analysis.Captures[slot].ValueType != parameter.ParameterType)
                continue;

            // Prove the rest of the window first. Only then read the invocation
            // slot; the substituted value is render-local and never plan-owned.
            try
            {
                operations[index] = LiteralSpecification(parameter.ParameterType, named ? "_window" : null);
                if (!TryRenderDecodedWindow(visitor, analysis, operations, call, out _))
                    return false;

                var values = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
                var current = values.ReadSlot(analysis, slot, visitor.QueryProvider);
                if (named && !WindowSql.IsValidWindowName(current as string))
                    throw new ArgumentException("A window name must be a non-empty SQL identifier.", "node");
                if (current is WindowFrame frame)
                {
                    if (frame.Type == WindowFrameType.Groups && !visitor.Dialect.SupportsWindowFrameGroups)
                        throw new NotSupportedException("The GROUPS window frame unit is not supported by this provider.");
                    if (frame.Exclusion is not null && !visitor.Dialect.SupportsWindowFrameExclusion)
                        throw new NotSupportedException("The EXCLUDE window frame clause is not supported by this provider.");
                    if (operations[over[0]].Symbol is MethodInfo { Name: nameof(SqlServerFunctions.median) })
                        throw new NotSupportedException(
                            "The median window function supports a partition-only OVER clause; a window ORDER BY or a frame is not supported.");
                }
                operations[index] = LiteralSpecification(parameter.ParameterType, current);
                if (!TryRenderDecodedWindow(visitor, analysis, operations, call, out sql))
                    throw new InvalidOperationException("The proved window specification changed during rendering.");
                return true;
            }
            finally
            {
                operations[index] = original;
            }
        }
        return false;

        static IrOperation LiteralSpecification(Type type, object? value) => new()
        {
            NodeType = ExpressionType.Constant,
            ResultType = type,
            Operand = new IrOperand { Kind = IrOperandKind.Literal, ValueType = type, LiteralValue = value },
        };
    }

    private static bool TryDecodeWindowBound(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation operand, out WindowFrameBound? bound)
    {
        bound = null;
        if (TryReadDecodedCapturedWindowValue(visitor, analysis, operations, operand, typeof(WindowFrameBound), out var constantValue)
            && constantValue is WindowFrameBound constant)
            bound = constant;
        else if (operand.Symbol is PropertyInfo { DeclaringType: var owner } property
            && owner == typeof(WindowFrameBound) && operand.Operand.Kind == IrOperandKind.StaticMember)
            bound = property.Name switch
            {
                nameof(WindowFrameBound.UnboundedPreceding) => WindowFrameBound.UnboundedPreceding,
                nameof(WindowFrameBound.CurrentRow) => WindowFrameBound.CurrentRow,
                nameof(WindowFrameBound.UnboundedFollowing) => WindowFrameBound.UnboundedFollowing,
                _ => null,
            };
        else if (operand.Symbol is MethodInfo { DeclaringType: var factory, IsStatic: true } method
            && factory == typeof(WindowFrameBound) && operand.CallOperands is [var argument]
            && TryReadDecodedWindowInt(visitor, analysis, operations, argument, out var offset))
            bound = method.Name switch
            {
                nameof(WindowFrameBound.Preceding) => WindowFrameBound.Preceding(offset),
                nameof(WindowFrameBound.Following) => WindowFrameBound.Following(offset),
                _ => null,
            };
        return bound is not null;
    }

    private static bool TryRenderCapturedWindowKey(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation call, out string sql)
    {
        sql = "";
        if (call.Symbol is not MethodInfo { Name: nameof(WindowFunction<int>.Over) } method
            || !call.HasCallReceiver || call.CallOperands is not { Length: > 1 } over)
            return false;
        var parameters = method.GetParameters();
        if (parameters.Length != over.Length - 1)
            return false;
        var captured = new List<(int Index, int Slot)>();
        var boundKeys = new Dictionary<int, string?>();
        var capturedFrame = -1;
        for (var i = 0; i < parameters.Length; i++)
        {
            var isFrame = parameters[i].ParameterType == typeof(WindowFrame);
            if (!isFrame && parameters[i].Name is not ("partitionBy" or "orderBy"))
                continue;
            if (!TryGetCaptureSlot(operations, over[i + 1], out var slot)
                || (uint)slot >= (uint)analysis.Captures.Length || (uint)slot >= (uint)analysis.SlotSources.Length
                || analysis.Captures[slot].ValueType != parameters[i].ParameterType)
                continue;
            if (isFrame)
                capturedFrame = slot;
            else
            {
                captured.Add((i, slot));
                boundKeys.Add(i, null);
            }
        }
        if (captured.Count == 0 || !TryRenderDecodedWindow(visitor, analysis, operations, call, out _,
            boundKeys: boundKeys, hasBoundFrame: capturedFrame >= 0))
            return false;

        var read = new List<(int Slot, object? Value)>(captured.Count);
        var specifications = new List<(int Index, List<RuntimeWindowKey> Keys)>(captured.Count);
        foreach (var (index, slot) in captured)
        {
            var receiver = analysis.Handles[slot] ?? throw new NullReferenceException();
            // Each specification occurrence is evaluated in the baseline order,
            // even when two instructions refer to the same captured member.
            var value = ValueExpressionAccessor.ReadSlot(analysis.Captures[slot], receiver, visitor.QueryProvider);
            read.Add((slot, value));
            if (!TryPlanRuntimeWindowKeys(visitor, value, out var keys))
            {
                foreach (var (readSlot, readValue) in read)
                    visitor.RememberWindowFallbackValue(analysis.SlotSources[readSlot], readValue);
                return false;
            }
            specifications.Add((index, keys));
        }

        WindowFrame? frame = null;
        if (capturedFrame >= 0)
        {
            var receiver = analysis.Handles[capturedFrame] ?? throw new NullReferenceException();
            frame = (WindowFrame?)ValueExpressionAccessor.ReadSlot(analysis.Captures[capturedFrame], receiver, visitor.QueryProvider);
            if (frame?.Type == WindowFrameType.Groups && !visitor.Dialect.SupportsWindowFrameGroups)
                throw new NotSupportedException("The GROUPS window frame unit is not supported by this provider.");
            if (frame?.Exclusion is not null && !visitor.Dialect.SupportsWindowFrameExclusion)
                throw new NotSupportedException("The EXCLUDE window frame clause is not supported by this provider.");
            if (frame is not null && operations[over[0]].Symbol is MethodInfo { Name: nameof(SqlServerFunctions.median) })
                throw new NotSupportedException(
                    "The median window function supports a partition-only OVER clause; a window ORDER BY or a frame is not supported.");
        }
        foreach (var (index, keys) in specifications)
        {
            if (keys.Count == 0)
                continue;
            var fragments = new string[keys.Count];
            for (var i = 0; i < keys.Count; i++)
            {
                var key = keys[i];
                var fragment = RenderRuntimeWindowKey(visitor, analysis, key);
                fragments[i] = key.Descending ? fragment + visitor.Kw(" desc") : fragment;
            }
            boundKeys[index] = string.Join(", ", fragments);
        }
        if (!TryRenderDecodedWindow(visitor, analysis, operations, call, out sql, boundKeys: boundKeys,
            hasBoundFrame: capturedFrame >= 0, boundFrame: frame))
            throw new InvalidOperationException("The proved window keys changed during rendering.");
        return true;
    }

    private sealed record RuntimeWindowKey(string? Sql, ParameterSource? Source, object? Handle, bool Descending,
        RuntimeWindowKey? Left = null, RuntimeWindowKey? Right = null);

    private static string RenderRuntimeWindowKey(BaseExpressionVisitor visitor, QueryAnalysis analysis, RuntimeWindowKey key)
    {
        if (key.Left is { } left && key.Right is { } right)
            return "(" + RenderRuntimeWindowKey(visitor, analysis, left) + key.Sql + RenderRuntimeWindowKey(visitor, analysis, right) + ")";
        if (key.Source is not { } source)
            return key.Sql!;
        if (!source.TryEvaluate(analysis.CommandRef, [key.Handle], out var value))
            throw new InvalidOperationException("The proved runtime window key could not be evaluated.");
        using var child = visitor.Clone();
        child.EmitPreparedFoldedParameter(value, stable: false, source);
        return child.ToString();
    }

    private static bool TryPlanRuntimeWindowKeys(BaseExpressionVisitor visitor, object? value, out List<RuntimeWindowKey> keys)
    {
        var planned = new List<RuntimeWindowKey>();
        keys = planned;
        switch (value)
        {
            case null:
                return true;
            case LambdaExpression single:
                if (!Append(single, false))
                    return false;
                break;
            case WindowOrder singleOrder:
                if (!Append(singleOrder.Expression, singleOrder.Direction == OrderDirection.Desc))
                    return false;
                break;
            case Expression<Func<object?>>[] partitions:
                foreach (var partition in partitions)
                    if (partition is not null && !Append(partition, false))
                        return false;
                break;
            case WindowOrder[] orders:
                foreach (var order in orders)
                    if (order is not null && !Append(order.Expression, order.Direction == OrderDirection.Desc))
                        return false;
                break;
            default:
                return false;
        }
        return true;

        bool Append(LambdaExpression lambda, bool descending)
        {
            using var builder = new QueryAnalysis.Builder();
            var writer = builder.Writer;
            if (!writer.WriteExpressionRoot(lambda) || writer.Roots is not { Count: 1 } roots)
                return false;
            var cursor = roots[0].Start;
            var packed = writer.ToPacked();
            var captures = writer.TakeCaptures(0) ?? [];
            if (!IrOperationDecoder.TryDecode(packed, ref cursor, captures, out var decoded))
                return false;
            if (TryRenderWindowKey(visitor, decoded, decoded[0], ordering: false, out var fragment)
                && fragment is not null)
            {
                planned.Add(new(fragment, null, null, descending));
                return true;
            }
            if (decoded[0].ChildIndex is not int body)
                return false;
            if (decoded[body].NodeType == ExpressionType.Convert && decoded[body].ResultType == typeof(object)
                && decoded[body].OperatorMethod is null && decoded[body].ChildIndex is int boxed)
                body = boxed;
            var handles = new object?[writer.HandleCount];
            writer.CopyHandlesTo(handles);
            if (Plan(body) is not { } key)
                return false;
            planned.Add(key with { Descending = descending });
            return true;

            RuntimeWindowKey? Plan(int index)
            {
                var expression = decoded[index];
                if (TryRenderPureOperand(visitor, decoded, expression, out var sql))
                    return new(sql, null, null, false);
                if (expression.Operand is { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
                    && (uint)slot < (uint)captures.Length && (uint)slot < (uint)handles.Length)
                    return new(null, ParameterSource.FromCapture(captures[slot]), handles[slot], false);
                if (expression.OperatorMethod is not null || expression.HasConversion
                    || expression.ChildIndex is not int left || expression.RightChildIndex is not int right
                    || expression.ResultType != typeof(int) && expression.ResultType != typeof(long))
                    return null;
                var infix = expression.NodeType switch
                {
                    ExpressionType.Add => " + ",
                    ExpressionType.Subtract => " - ",
                    ExpressionType.Multiply => " * ",
                    ExpressionType.Divide => " / ",
                    _ => null,
                };
                return infix is not null && Plan(left) is { } lhs && Plan(right) is { } rhs
                    ? new(infix, null, null, false, lhs, rhs) : null;
            }
        }
    }

    private static bool TryRenderBoundPercentile(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation call, out string sql)
    {
        sql = "";
        if (!visitor.Dialect.SupportsPercentileWindow || !ReferenceEquals(visitor.QueryProvider, analysis.CommandRef)
            || call.Symbol is not MethodInfo { Name: nameof(WindowFunction<int>.Over) }
            || !call.HasCallReceiver || call.CallOperands is not { Length: > 0 } over
            || operations[over[0]] is not { CallOperands: [_, var index, _],
                Symbol: MethodInfo { DeclaringType: var owner, Name: var name } }
            || owner != typeof(CommonFunctions)
            || name is not (nameof(CommonFunctions.percentile_cont) or nameof(CommonFunctions.percentile_disc)))
            return false;

        var fraction = operations[index];
        var source = analysis.FindComputedSource(fraction.InstructionIndex);
        if (source is null && fraction.Operand is { Kind: IrOperandKind.CaptureSlot, SlotIndex: var slot }
            && (uint)slot < (uint)analysis.Captures.Length)
            source = ParameterSource.FromCapture(analysis.Captures[slot]);

        // Prove that the complete window is renderable before reading the fraction.
        if (source is null || fraction.ResultType != typeof(double)
            || !TryRenderDecodedWindow(visitor, analysis, operations, call, out _, boundFraction: "0")
            || !InvocationSlotBinder.TryResolveSourceHandles(source, analysis.Captures, analysis.Handles, out var handles))
            return false;
        var provider = AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect);
        source = source.WithTransform(value =>
        {
            AdvancedAggregateTranslator.ValidateFraction(Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture), name, provider);
            return value;
        });
        if (!source.TryEvaluate(analysis.CommandRef, handles, out var value))
            return false;
        using var operand = visitor.Clone();
        operand.EmitPreparedFoldedParameter(value, stable: false, source);
        if (!TryRenderDecodedWindow(visitor, analysis, operations, call, out sql, boundFraction: operand.ToString()))
            throw new InvalidOperationException("The proved percentile window changed during rendering.");
        return true;
    }

    private static bool TryRenderWindowKeys(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation operand, bool ordering, out string? sql)
    {
        if (operand.NodeType != ExpressionType.NewArrayInit || operand.ArrayElements is not { } elements)
            return TryRenderWindowKey(visitor, operations, operand, ordering, out sql, analysis);

        sql = null;
        var fragments = new List<string>(elements.Length);
        foreach (var element in elements)
        {
            if (!TryRenderWindowKey(visitor, operations, operations[element], ordering, out var fragment, analysis))
                return false;
            if (fragment is not null)
                fragments.Add(fragment);
        }
        if (fragments.Count != 0)
            sql = string.Join(", ", fragments);
        return true;
    }

    private static bool TryRenderWindowKey(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation operand, bool ordering, out string? sql, QueryAnalysis? analysis = null)
    {
        sql = null;
        if (operand.Operand is { Kind: IrOperandKind.Literal, LiteralValue: null })
            return true;
        var descending = false;
        if (ordering && operand.Symbol is MethodInfo { DeclaringType: var owner, Name: var method }
            && owner == typeof(CommonFunctions) && method is nameof(CommonFunctions.asc) or nameof(CommonFunctions.desc)
            && operand.CallOperands is [_, var key])
        {
            descending = method == nameof(CommonFunctions.desc);
            operand = operations[key];
        }
        if (operand.NodeType == ExpressionType.Quote && operand.ChildIndex is int quoted)
            operand = operations[quoted];
        if (operand.NodeType != ExpressionType.Lambda || operand.ParameterTypes is not { Length: 0 }
            || operand.ChildIndex is not int body)
            return false;
        var bodyIndex = body;
        operand = operations[body];
        if (operand.NodeType == ExpressionType.Convert && operand.ResultType == typeof(object)
            && operand.OperatorMethod is null && operand.ChildIndex is int boxed)
        {
            bodyIndex = boxed;
            operand = operations[boxed];
        }
        if (analysis is null)
        {
            if (!TryRenderPureOperand(visitor, operations, operand, out sql))
                return false;
        }
        else if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, bodyIndex, out sql))
            return false;
        if (descending)
            sql += visitor.Kw(" desc");
        return true;
    }

    private static bool TryCompileDecodedDerivedColumn(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        var end = cursor;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var operations)
            || operations.Length != 2
            || operations[0] is not { NodeType: ExpressionType.MemberAccess,
                Operand: { Kind: IrOperandKind.Column, SourceType: { } source,
                    ProjectionSlot: null, AliasOrdinal: < 0 } } operation
            || operation.ResultType == typeof(bool)
            || visitor.ColumnsProvider.FindQueryCommand(source, visitor.IncludeNestedSources).Item2 is null
            || !TryRenderDecodedString(visitor, operations, operation, false, out var sql, operation.ResultType))
            return false;
        cursor = end;
        if (emit)
        {
            visitor.Builder!.Append(sql);
            QueryIrDiagnostics.OnDecodedSqlDerivedColumnEmitted(analysis.CommandRef, analysis);
        }
        return true;
    }

    // Infer only names fixed by declaration or by a simple mapped pass-through.
    // A computed defining projection is not re-rendered to discover its spelling.
    private static bool TryRenderDeclaredDerivedColumn(BaseExpressionVisitor visitor, QueryCommand source,
        PropertyInfo member, string? alias, out string sql)
    {
        sql = "";
        if (source.SelectList is not { } columns)
            return false;
        SelectExpression? match = null;
        foreach (var column in columns)
        {
            if (column.PropertyName != member.Name)
                continue;
            if (match is not null)
                return false;
            match = column;
        }
        if (match is null)
            return false;
        var name = source.From?.ColumnShape is not null || MemberTranslator.IsTypedCteProducer(visitor, source)
            ? member.Name
            : ResolveDerivedOutputName(match);
        if (string.IsNullOrEmpty(name))
            return false;
        sql = QualifyDerivedColumn(visitor, alias, name);
        return true;
    }

    private static string? ResolveDerivedOutputName(SelectExpression column)
    {
        if (column.IsProjectionOutputReference && column.OutputName is { Length: > 0 } outputReference)
            return outputReference;
        var propertyName = column.PropertyName;
        if (string.IsNullOrEmpty(propertyName))
            return column.OutputName;
        if (column.PhysicalColumnName is { Length: > 0 } physical
            && string.Equals(physical, propertyName, StringComparison.OrdinalIgnoreCase))
            return physical;
        if (TryGetDerivedColumnReferenceName(column.Expression, out var referenceName)
            && string.Equals(referenceName, propertyName, StringComparison.OrdinalIgnoreCase))
            return referenceName;
        return propertyName;
    }

    private static bool TryGetDerivedColumnReferenceName(Expression? expression, out string name)
    {
        name = "";
        if (expression is LambdaExpression lambda)
            expression = lambda.Body;
        if (expression is not null
            && TypeFacts.UnwrapConvert(expression) is MethodCallExpression
            {
                Method: { DeclaringType: var declaringType, Name: nameof(SqlFunctions.Column) },
                Arguments: [_, ConstantExpression { Value: string column }]
            }
            && declaringType == typeof(SqlFunctions))
        {
            name = column;
            return true;
        }
        return false;
    }

    private static string QualifyDerivedColumn(BaseExpressionVisitor visitor, string? alias, string name)
        => (alias is null ? "" : alias + ".") + visitor.Dialect.MakeColumnReference(name);

    private static bool IsDirectProjectionSource(QueryCommand command, Type? projectionType, int oneBasedSlot)
    {
        if (projectionType is null || oneBasedSlot <= 0 || command.EntityType != projectionType
            || command.From?.SubQuery is not null || command.From?.ColumnShape is not null)
            return false;
        return ProjectionAliasCache.GetOccurrence(projectionType, oneBasedSlot - 1) is not null;
    }


    private static bool Compile(BaseExpressionVisitor visitor, QueryAnalysis analysis, PackedShapeTokens program,
        ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool predicate, bool emit)
    {
        if (node.Kind != RawShapeTokenKind.Node)
            return false;
        var op = (ExpressionType)node.Bits;

        if (!predicate
            && op is ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.MemberAccess
            && TryCompileOuterMarker(visitor, analysis, program, ref cursor, node, emit))
            return true;

        if (!predicate && op == ExpressionType.MemberAccess
            && TryCompileDecodedDerivedColumn(visitor, analysis, program, ref cursor, node, emit))
            return true;

        if (!predicate && op is ExpressionType.New or ExpressionType.Call)
        {
            var end = cursor;
            if (IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var decoded)
                && analysis.FindComputedSource(decoded[0].InstructionIndex) is { } computed
                && InvocationSlotBinder.TryResolveSourceHandles(computed, analysis.Captures, analysis.Handles, out var handles))
            {
                if (emit)
                {
                    if (!ReferenceEquals(visitor.QueryProvider, analysis.CommandRef)
                        || !computed.TryEvaluate(analysis.CommandRef, handles, out var value))
                        return false;
                    visitor.EmitPreparedFoldedParameter(value, stable: false, computed);
                    QueryIrDiagnostics.OnDecodedSqlCallEmitted(analysis.CommandRef, analysis);
                }
                cursor = end;
                return true;
            }
        }
        if (!predicate && op == ExpressionType.Call
            && TryCompileCallWithComputedArguments(visitor, analysis, program, ref cursor, node, emit))
            return true;

        if (op == ExpressionType.New
            && TryCompileValueTypeConstructorOperand(visitor, analysis, program, ref cursor, node, emit))
            return true;
        if (op == ExpressionType.New
            && TryCompileStringConstructorOperand(visitor, analysis, program, ref cursor, node, emit))
            return true;

        if (op == ExpressionType.Not && node.Payload is Type notType && TypeFacts.IsBoolean(notType))
            return CompileLogicalNot(visitor, analysis, program, ref cursor, emit);
        if (op == ExpressionType.MemberAccess &&
            TryCompilePresence(visitor, analysis, program, ref cursor, node, negated: false, emit))
            return true;

        if (op is ExpressionType.Conditional or ExpressionType.Switch)
        {
            if (predicate && (node.Payload is not Type caseType || !TypeFacts.IsBoolean(caseType)))
                return false;
            return op == ExpressionType.Conditional
                ? CompileConditional(visitor, analysis, program, ref cursor, node, emit)
                : CompileSwitch(visitor, analysis, program, ref cursor, node, emit);
        }

        if (!predicate && (op == ExpressionType.Coalesce || op == ExpressionType.OnesComplement
                || (op == ExpressionType.Not && node.Payload is Type type && !TypeFacts.IsBoolean(type)))
            && TryCompilePureOperator(visitor, analysis, program, ref cursor, node, emit))
            return true;

        var storeSymbolCursor = cursor;
        if (!predicate && (op == ExpressionType.MemberAccess || op == ExpressionType.Call)
            && storeSymbolCursor.Next(program).Payload is MemberInfo { Name: "Count" or "get_Item" }
            && TryCompileDynamicValue(visitor, analysis, program, ref cursor, node, emit))
            return true;

        if (predicate && op == ExpressionType.Call
            && TryCompileMembership(visitor, analysis, program, ref cursor, node, emit))
            return true;
        if (!predicate && (op is ExpressionType.Call or ExpressionType.Index or ExpressionType.ArrayIndex)
            && TryCompileLookup(visitor, analysis, program, ref cursor, node, emit))
            return true;

        var symbolCursor = cursor;
        if (op == ExpressionType.Call || (op == ExpressionType.MemberAccess && !predicate
            && symbolCursor.Next(program).Payload is MemberInfo { DeclaringType: { } declaringType } member
            && (TypeFacts.IsTupleLike(declaringType) || member.Name == "Count" || member is PropertyInfo property && IsScalarMember(property))))
        {
            var end = cursor;
            if (IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var decoded)
                && (op == ExpressionType.Call
                    ? TryRenderPureCallOperand(visitor, analysis, decoded, predicate, emit, out var fragment)
                    : TryRenderScalarMember(visitor, decoded, decoded[0], out fragment, analysis, emit)
                        || TryRenderInlineTupleElement(visitor, decoded, decoded[0], out fragment, analysis)
                        || TryRenderDynamicStoreFact(visitor, analysis, decoded, decoded[0], predicate, out fragment)))
            {
                cursor = end;
                if (emit)
                {
                    visitor.NeedAliasForColumn = true;
                    visitor.Builder!.Append(fragment);
                }
                return true;
            }
        }

        // Conversions and unary arithmetic are typed operations in the stream: the header carries
        // the lifted flags and any overload, the operand is the next subtree. A numeric conversion
        // renders as the legacy cast, a same-underlying or boxing conversion is transparent, and
        // a user-defined conversion method keeps the legacy fallback.
        if (op is ExpressionType.Convert or ExpressionType.ConvertChecked)
            return CompileConvert(visitor, analysis, program, ref cursor, node, predicate, emit);
        if (op is ExpressionType.Negate or ExpressionType.NegateChecked)
            return CompileUnaryOperator(visitor, analysis, program, ref cursor, "-", emit);
        if (op is ExpressionType.UnaryPlus)
            return CompileUnaryOperator(visitor, analysis, program, ref cursor, "+", emit);

        var logical = op is ExpressionType.AndAlso or ExpressionType.OrElse;
        var bitwise = op is ExpressionType.And or ExpressionType.Or or ExpressionType.LeftShift or ExpressionType.RightShift;
        if (bitwise)
        {
            var bitType = node.Payload as Type;
            var integral = bitType is null ? null : Nullable.GetUnderlyingType(bitType) ?? bitType;
            if (integral != typeof(int) && integral != typeof(long))
                return false;
        }
        var infix = op switch
        {
            ExpressionType.And => " & ",
            ExpressionType.Or => " | ",
            ExpressionType.LeftShift => " << ",
            ExpressionType.RightShift => " >> ",
            ExpressionType.AndAlso => visitor.Kw(" and "),
            ExpressionType.OrElse => visitor.Kw(" or "),
            ExpressionType.Equal => " = ",
            ExpressionType.NotEqual => " != ",
            ExpressionType.LessThan => " < ",
            ExpressionType.LessThanOrEqual => " <= ",
            ExpressionType.GreaterThan => " > ",
            ExpressionType.GreaterThanOrEqual => " >= ",
            ExpressionType.Add => " + ",
            ExpressionType.Subtract => " - ",
            ExpressionType.Multiply => " * ",
            ExpressionType.Divide => " / ",
            ExpressionType.Modulo => " % ",
            _ => null
        };

        if (infix is null)
        {
            if (predicate && node.Payload is Type booleanType && TypeFacts.IsBoolean(booleanType)
                && op is ExpressionType.MemberAccess or ExpressionType.Constant)
            {
                using var scalar = visitor.Clone();
                if (!ReadOperand(scalar, program, ref cursor, node, out var boolean, allowBoolean: true, analysis: analysis))
                    return false;
                if (emit)
                {
                    boolean.Emit(scalar, analysis);
                    // Clone adopts the scalar visitor; finalization relocates its
                    // occurrences in the parent exactly once.
                    visitor.Builder!.Append(visitor.Dialect.MakeBooleanValuePredicate(scalar.ToString()));
                }
                return true;
            }
            if (predicate || !ReadOperand(visitor, program, ref cursor, node, out var value, analysis: analysis))
                return false;
            if (emit)
                value.Emit(visitor, analysis);
            return true;
        }

        // The header distinguishes overloads and lifted operators in the stream; the SQL infix is
        // the same for every built-in overload of a supported operator. A conversion operand
        // (a user-defined equality shape) keeps the legacy fallback, which owns its semantics.
        if (!IrOperationDecoder.TryReadOperatorHeader(program, ref cursor, out var header) || header.HasConversion
            || (bitwise && header.Method is not null))
            return false;
        if (predicate != (node.Payload is Type result && result == typeof(bool)))
            return false;
        var isComparison = op is ExpressionType.Equal or ExpressionType.NotEqual
            or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
            or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual;
        if (predicate && isComparison && TryCompileTupleComparison(
                visitor, analysis, program, ref cursor, infix, emit))
            return true;
        if (predicate && op is ExpressionType.Equal or ExpressionType.NotEqual
            && TryCompileArrayAggComparison(visitor, analysis, program, ref cursor, op, infix, emit))
            return true;
        if (predicate && op is ExpressionType.Equal or ExpressionType.NotEqual
            && TryCompileLiteralNullComparison(visitor, analysis, program, ref cursor, op, emit))
            return true;
        if (predicate && header.Method is null && op is ExpressionType.Equal or ExpressionType.NotEqual
            && TryCompileConvertedCaseComparison(visitor, analysis, program, ref cursor, infix, emit))
            return true;
        if (predicate && op is ExpressionType.Equal or ExpressionType.NotEqual
            && (header.Method is null || header.Method.DeclaringType == typeof(string)
                && header.Method.Name == (op == ExpressionType.Equal ? "op_Equality" : "op_Inequality"))
            && TryCompileCapturedNullableComparison(visitor, analysis, program, ref cursor, op, emit))
            return true;
        // String concatenation (issue #583, defect 583-TVF-JOIN-IR-STRING-CONCAT-NUMERIC-ADD):
        // a string-typed Add must keep string semantics through the dialect concat form
        // (authored PredicateTranslator contract) — the numeric `+` infix would silently
        // change meaning on SQLite/Postgres (`||`) and MySQL/ClickHouse (`concat(...)`).
        // Operands are rendered separately so MakeConcat owns the operator/form.
        if (op == ExpressionType.Add && node.Payload is Type concatResult && concatResult == typeof(string))
        {
            using var leftVisitor = visitor.Clone();
            var concatFirst = cursor.Next(program);
            if (!TryCompileComparisonOperand(leftVisitor, analysis, program, ref cursor, concatFirst, predicate: false, comparison: false, emit))
                return false;
            using var rightVisitor = visitor.Clone();
            var concatSecond = cursor.Next(program);
            if (!TryCompileComparisonOperand(rightVisitor, analysis, program, ref cursor, concatSecond, predicate: false, comparison: false, emit))
                return false;
            if (emit)
            {
                visitor.NeedAliasForColumn = true;
                visitor.Builder!.Append('(');
                visitor.Builder!.Append(visitor.Dialect.MakeConcat([leftVisitor.ToString(), rightVisitor.ToString()]));
                visitor.Builder!.Append(')');
            }
            return true;
        }
        var wrap = !predicate || op is not (ExpressionType.Equal or ExpressionType.NotEqual);
        if (emit && wrap)
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append('(');
        }
        var first = cursor.Next(program);
        if (!TryCompileComparisonOperand(visitor, analysis, program, ref cursor, first, logical, isComparison && !logical, emit))
            return false;
        if (emit)
            visitor.Builder!.Append(infix);
        var second = cursor.Next(program);
        if (!TryCompileComparisonOperand(visitor, analysis, program, ref cursor, second, logical, isComparison && !logical, emit))
            return false;
        if (emit && wrap)
            visitor.Builder!.Append(')');
        return true;
    }

    private static bool TryCompileConvertedCaseComparison(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, string infix, bool emit)
    {
        if (visitor is not WhereExpressionVisitor || visitor.ConverterContext is not null
            || visitor.ColumnsProvider.HasAliases && !visitor.DontNeedAlias
            || visitor.ColumnsProvider.FindQueryCommand(visitor.EntityType, visitor.IncludeNestedSources).Item2 is not null)
            return false;
        var end = cursor;
        var first = end.Next(program);
        if (first.Kind != RawShapeTokenKind.Node
            || (ExpressionType)first.Bits is not (ExpressionType.MemberAccess or ExpressionType.Conditional or ExpressionType.Switch))
            return false;
        var firstStart = end;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, first, out var left))
            return false;
        var second = end.Next(program);
        var secondStart = end;
        var columnFirst = left[0].NodeType == ExpressionType.MemberAccess;
        if (second.Kind != RawShapeTokenKind.Node || (columnFirst
            ? (ExpressionType)second.Bits is not (ExpressionType.Conditional or ExpressionType.Switch)
            : (ExpressionType)second.Bits != ExpressionType.MemberAccess)
            || !IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, second, out var right))
            return false;
        var column = (columnFirst ? left : right)[0].Operand;
        var arms = columnFirst ? right : left;
        if (column is not { Kind: IrOperandKind.Column, Member: PropertyInfo property,
                SourceType: { } source, ProjectionSlot: null, AliasOrdinal: -1 }
            || source != visitor.EntityType || !arms.Any(static arm => arm.Operand.Kind == IrOperandKind.Column)
            || MemberTranslator.ResolveConverter(visitor, property) is not { } converter
            || property.GetPropertyColumnName(visitor.Options, source) is not { Length: > 0 } name)
            return false;

        var start = columnFirst ? secondStart : firstStart;
        var token = columnFirst ? second : first;
        using var branch = visitor.Clone();
        branch.ConverterContext = converter;
        if (!Compile(branch, analysis, program, ref start, token, predicate: false, emit))
            return false;
        if (emit)
        {
            var sql = branch.ToString();
            if (!columnFirst)
                visitor.Builder!.Append(sql).Append(infix);
            MemberTranslator.AppendColumn(visitor, name, MemberTranslator.ResolveCollation(visitor, source, property));
            if (columnFirst)
                visitor.Builder!.Append(infix).Append(sql);
        }
        cursor = end;
        return true;
    }

    private static bool TryCompileCallWithComputedArguments(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        var end = cursor;
        var symbol = end.Next(program);
        if (symbol.Payload is not MethodInfo { IsStatic: true, DeclaringType: var owner } method)
            return false;
        var isMath = owner == typeof(Math);
        var attribute = isMath ? null : ScalarFunctionTranslator.ResolveSqlFunctionAttribute(method);
        if (!isMath && (attribute is null || !ScalarFunctionTranslator.CanDispatchDecodedAttribute(method)))
            return false;
        end = cursor;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var operations)
            || operations[0].CallOperands is not { } arguments)
            return false;
        var name = isMath ? MathFunctionTranslator.ResolveName(method.Name, arguments.Length) : null;
        if (isMath && name is null)
            return false;
        var fragments = new string[arguments.Length];
        var types = new Type[arguments.Length];
        var computed = new ParameterSource?[arguments.Length];
        var handles = new object?[]?[arguments.Length];
        var hasComputed = false;
        for (var i = 0; i < arguments.Length; i++)
        {
            var argument = operations[arguments[i]];
            types[i] = argument.ResultType;
            if (analysis.FindComputedSource(argument.InstructionIndex) is { } source)
            {
                if (!InvocationSlotBinder.TryResolveSourceHandles(source, analysis.Captures, analysis.Handles, out handles[i]))
                    return false;
                computed[i] = source;
                hasComputed = true;
            }
            else if (!TryRenderPureOperand(visitor, operations, argument, out fragments[i]))
                return false;
        }
        if (!hasComputed)
            return false;
        cursor = end;
        if (!emit)
            return true;
        if (!ReferenceEquals(visitor.QueryProvider, analysis.CommandRef))
            return false;
        for (var i = 0; i < fragments.Length; i++)
        {
            if (computed[i] is not { } source)
                continue;
            if (!source.TryEvaluate(analysis.CommandRef, handles[i], out var value))
                return false;
            using var child = visitor.Clone();
            child.EmitPreparedFoldedParameter(value, stable: false, source);
            fragments[i] = child.ToString();
        }
        string sql;
        if (name is not null)
            sql = visitor.Dialect.MakeMathFunction(name, fragments, types);
        else
        {
            using var wrapper = visitor.Clone();
            ScalarFunctionTranslator.BeginAttributedCall(wrapper, method, attribute!);
            wrapper.Builder!.AppendJoin(", ", fragments).Append(')');
            sql = wrapper.ToString();
        }
        if (visitor.Capture is { } capture)
            for (var i = 0; i < computed.Length; i++)
                if (computed[i] is not null && (sql.IndexOf(fragments[i], StringComparison.Ordinal) < 0
                    || sql.IndexOf(fragments[i], StringComparison.Ordinal) != sql.LastIndexOf(fragments[i], StringComparison.Ordinal)))
                    capture.NotifyUnresolved();
        visitor.NeedAliasForColumn = true;
        visitor.Builder!.Append(sql);
        QueryIrDiagnostics.OnDecodedSqlCallEmitted(analysis.CommandRef, analysis);
        return true;
    }

    private static bool TryCompileCapturedNullableComparison(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, ExpressionType op, bool emit)
    {
        if (!visitor.NullSafePredicateEnabled || visitor.ConverterContext is not null)
            return false;
        var end = cursor;
        var token = end.Next(program);
        if (token.Payload is not Type type)
            return false;
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (!(type == typeof(string) || type != underlying && (underlying == typeof(int) || underlying == typeof(long)))
            || !ReadOperand(visitor, program, ref end, token, out var first, analysis: analysis))
            return false;
        token = end.Next(program);
        if (token.Payload as Type != type || !ReadOperand(visitor, program, ref end, token, out var second, analysis: analysis))
            return false;

        var column = first.Column is not null ? first : second;
        var capture = first.Column is not null ? second : first;
        if (column.Column is null || capture.Slot < 0)
            return false;
        cursor = end;
        if (!emit)
            return true;

        var previous = visitor.ParameterTypeContext;
        visitor.ParameterTypeContext = ParameterTypeInfo.FromProviderType(underlying, null, null);
        try
        {
            visitor.NeedAliasForColumn = true;
            var values = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
            PredicateTranslator.AppendCapturedNullableComparison(visitor, op == ExpressionType.Equal,
                () => column.Emit(visitor, analysis), () => capture.Emit(visitor, analysis, values));
        }
        finally
        {
            visitor.ParameterTypeContext = previous;
        }
        return true;
    }

    private static bool TryCompilePureOperator(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        var end = cursor;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var operations)
            || !TryRenderPureOperator(visitor, operations, operations[0], out var sql))
            return false;
        cursor = end;
        if (emit)
        {
            if ((ExpressionType)node.Bits != ExpressionType.Coalesce)
                visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(sql);
        }
        return true;
    }

    private static bool CompileLogicalNot(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, bool emit)
    {
        if (visitor.ConverterContext is not null
            || !IrOperationDecoder.TryReadOperatorHeader(program, ref cursor, out var header)
            || header.Method is not null || header.HasConversion)
            return false;
        var operand = cursor.Next(program);
        if (TryCompilePresence(visitor, analysis, program, ref cursor, operand, negated: true, emit))
            return true;
        // Presence checks and bare boolean values have distinct legacy lowering.
        if ((ExpressionType)operand.Bits is not (ExpressionType.Equal or ExpressionType.NotEqual
            or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
            or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
            or ExpressionType.AndAlso or ExpressionType.OrElse))
            return false;
        using var condition = new ConditionalTestVisitor(visitor.Options);
        if (!Compile(condition, analysis, program, ref cursor, operand, predicate: true, emit))
            return false;
        if (emit)
        {
            visitor.NeedAliasForColumn = true;
            PredicateTranslator.AppendLogicalNot(visitor, visitor.Kw("not"), condition.ToString(), condition.Recorder);
        }
        return true;
    }

    private static bool TryCompilePresence(BaseExpressionVisitor visitor, QueryAnalysis analysis, PackedShapeTokens program,
        ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool negated, bool emit)
    {
        if (!visitor.NullSafePredicateEnabled || node.Kind != RawShapeTokenKind.Node
            || (ExpressionType)node.Bits != ExpressionType.MemberAccess)
            return false;
        var end = cursor;
        if (end.Next(program).Payload is not PropertyInfo
            { Name: nameof(Nullable<int>.HasValue), DeclaringType: { } owner }
            || Nullable.GetUnderlyingType(owner) is null)
            return false;
        var receiver = end.Next(program);
        if (!ReadOperand(visitor, program, ref end, receiver, out var column, analysis: analysis) || column.Column is null)
            return false;
        cursor = end;
        if (emit)
        {
            visitor.NeedAliasForColumn = true;
            // This operand is known to be a mapped column and cannot emit a parameter.
            column.EmitColumn(visitor);
            visitor.Builder!.Append(visitor.Kw(negated ? " is null" : " is not null"));
        }
        return true;
    }

    private static bool CompileConditional(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        if (node.Payload is not Type resultType)
            return false;

        using var test = new ConditionalTestVisitor(visitor.Options with { DontNeedAlias = false });
        using var yes = visitor.Clone();
        using var no = visitor.Clone();
        // Reuse the branch scope only for simple bound values. Compound values under
        // a converter require the existing whole-value folding semantics.
        var testToken = cursor.Next(program);
        if (!Compile(test, analysis, program, ref cursor, testToken, true, emit)
            || !CompileCaseBranch(yes, analysis, program, ref cursor, emit)
            || !CompileCaseBranch(no, analysis, program, ref cursor, emit))
            return false;
        if (emit)
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(PredicateTranslator.RenderConditional(visitor, resultType,
                test.ToString(), yes.ToString(), no.ToString()));
        }
        return true;

    }

    private static bool CompileCaseBranch(BaseExpressionVisitor branch, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor position, bool emit)
    {
        var first = position.Next(program);
        if (branch.ConverterContext is not null)
        {
            var end = position;
            if (analysis.FindConvertedBranchSource(position.Index - 1) is { } source
                && IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, first, out _)
                && InvocationSlotBinder.TryResolveSourceHandles(source, analysis.Captures, analysis.Handles, out var handles))
            {
                if (emit)
                {
                    if (!ReferenceEquals(branch.QueryProvider, analysis.CommandRef) || !source.TryEvaluate(analysis.CommandRef, handles, out var value))
                        return false;
                    branch.EmitPreparedFoldedParameter(value, stable: false, source);
                }
                position = end;
                return true;
            }
            end = position;
            if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, first, out var decoded)
                || decoded[0].Operand.Kind != IrOperandKind.CaptureSlot)
                return false;
        }
        // Boolean CASE arms are scalar values, not predicates. Admit only the
        // ordinary literal/capture/column operand grammar here.
        if (first.Payload is Type type && TypeFacts.IsBoolean(type))
        {
            if (!ReadOperand(branch, program, ref position, first, out var value, allowBoolean: true, analysis: analysis))
                return false;
            if (emit)
                value.Emit(branch, analysis);
            return true;
        }
        return Compile(branch, analysis, program, ref position, first, false, emit);
    }

    private static bool CompileSwitch(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        if (node.Payload is not Type resultType
            || cursor.Next(program).Kind != RawShapeTokenKind.Null)
            return false;
        var selectorToken = cursor.Next(program);
        var selectorStart = cursor;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref cursor, analysis.Captures, selectorToken, out _))
            return false;

        // Packed order places the fallback before the cases. Resolve its boundary
        // without emission so binding still follows the SQL visitor's order.
        var fallback = cursor;
        var fallbackToken = cursor.Next(program);
        var hasFallback = fallbackToken.Kind != RawShapeTokenKind.Null;
        if (hasFallback && !IrOperationDecoder.TryDecodeOperand(program, ref cursor, analysis.Captures, fallbackToken, out _))
            return false;
        var cases = cursor.Next(program);
        if (cases.Kind != RawShapeTokenKind.Count || cases.Bits < 0)
            return false;
        if (cases.Bits == 0)
        {
            // Like the legacy zero-case branch, do not evaluate the selector.
            if (hasFallback && !CompileCaseBranch(visitor, analysis, program, ref fallback, emit))
                return false;
            if (emit)
            {
                visitor.NeedAliasForColumn = true;
                if (!hasFallback)
                    visitor.Builder!.Append(visitor.Kw("null"));
            }
            return true;
        }

        using var selector = visitor.Clone();
        selector.ConverterContext = null;
        if (!Compile(selector, analysis, program, ref selectorStart, selectorToken, false, emit))
            return false;

        var sql = visitor.BuilderPool.Get();
        try
        {
            if (emit)
                sql.Append(visitor.Kw("case"));
            for (var i = 0; i < cases.Bits; i++)
            {
                using var body = visitor.Clone();
                if (!CompileCaseBranch(body, analysis, program, ref cursor, emit))
                    return false;
                var tests = cursor.Next(program);
                if (tests.Kind != RawShapeTokenKind.Count || tests.Bits <= 0)
                    return false;
                for (var j = 0; j < tests.Bits; j++)
                {
                    using var test = visitor.Clone();
                    test.ConverterContext = null;
                    var token = cursor.Next(program);
                    if (!Compile(test, analysis, program, ref cursor, token, false, emit))
                        return false;
                    if (emit)
                        PredicateTranslator.AppendSwitchArm(visitor, sql, selector.ToString(), test.ToString(), body.ToString());
                }
            }

            using var otherwise = visitor.Clone();
            if (hasFallback && !CompileCaseBranch(otherwise, analysis, program, ref fallback, emit))
                return false;
            if (emit)
            {
                sql.Append(visitor.Kw(" else ")).Append(hasFallback ? otherwise.ToString() : visitor.Kw("null"))
                    .Append(visitor.Kw(" end"));
                visitor.NeedAliasForColumn = true;
                visitor.Builder!.Append(visitor.Dialect.MakeCase(sql.ToString(), TypeFacts.IsBoolean(resultType),
                    visitor.IsPredicateContext, visitor.KeywordCase));
            }
            return true;
        }
        finally
        {
            visitor.BuilderPool.Return(sql);
        }
    }

    private sealed class ConditionalTestVisitor(VisitorOptions options) : WhereExpressionVisitor(options);

    private static bool TryRenderPureOperator(BaseExpressionVisitor visitor, IrOperation[] operations,
        IrOperation operation, out string sql)
    {
        sql = "";
        if (operation.OperatorMethod is not null || operation.HasConversion
            || operation.ChildIndex is not int child)
            return false;
        if (operation.NodeType == ExpressionType.Coalesce && operation.RightChildIndex is int right
            && !TypeFacts.IsBoolean(operation.ResultType)
            && TryRenderPureOperand(visitor, operations, operations[child], out var leftSql)
            && TryRenderPureOperand(visitor, operations, operations[right], out var rightSql))
        {
            sql = PredicateTranslator.RenderCoalesce(visitor, operation.ResultType, leftSql, rightSql);
            return true;
        }
        if (operation.NodeType is ExpressionType.Not or ExpressionType.OnesComplement
            && !TypeFacts.IsBoolean(operation.ResultType)
            && TryRenderPureOperand(visitor, operations, operations[child], out var value))
        {
            sql = visitor.Dialect.MakeOnesComplement(value);
            return true;
        }
        return false;
    }

    private static bool TryCompileArrayAggComparison(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, ExpressionType operation, string infix,
        bool emit)
    {
        var end = cursor;
        var leftToken = end.Next(program);
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, leftToken, out var leftOps))
            return false;
        var rightToken = end.Next(program);
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, rightToken, out var rightOps))
            return false;

        var leftIndex = UnwrapBoxedComparisonOperand(leftOps, 0);
        var rightIndex = UnwrapBoxedComparisonOperand(rightOps, 0);
        if (!TryReadDecodedArrayAggCall(leftOps, leftIndex, out var aggMethod, out var aggOperands))
            return false;
        var other = rightOps[rightIndex];
        var otherIsNull = other.NodeType == ExpressionType.Constant
            && other.Operand is { Kind: IrOperandKind.Literal, LiteralValue: null };
        var otherIsCapture = !otherIsNull
            && other.ResultType == leftOps[leftIndex].ResultType
            && TryGetDecodedCapturedMemberChainSlot(analysis, rightOps, rightIndex, out _);
        if (!otherIsNull && !otherIsCapture)
            return false;

        if (!TryRenderDecodedProviderScalarCall(visitor, analysis, leftOps, aggMethod, aggOperands,
                out var aggregateSql, validateOnly: !emit, requireBatchedScalarCatalog: true))
            return false;

        if (otherIsNull)
        {
            if (emit)
            {
                visitor.Builder!.Append(aggregateSql);
                visitor.Builder!.Append(visitor.Kw(operation == ExpressionType.Equal ? " is null" : " is not null"));
            }
            cursor = end;
            return true;
        }

        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, rightOps, rightIndex, out var otherSql, emit))
            return false;
        if (emit)
        {
            visitor.Builder!.Append(aggregateSql);
            visitor.Builder!.Append(infix);
            visitor.Builder!.Append(otherSql);
        }
        cursor = end;
        return true;

        static int UnwrapBoxedComparisonOperand(IrOperation[] operations, int index)
        {
            while ((uint)index < (uint)operations.Length)
            {
                var operation = operations[index];
                if (operation.NodeType is not (ExpressionType.Convert or ExpressionType.ConvertChecked)
                    || operation.OperatorMethod is not null
                    || operation.ResultType != typeof(object)
                    || operation.ChildIndex is not int child
                    || (uint)child >= (uint)operations.Length)
                    break;
                index = child;
            }
            return index;
        }

        static bool TryReadDecodedArrayAggCall(IrOperation[] operations, int index,
            out MethodInfo method, out int[] operands)
        {
            method = null!;
            operands = [];
            if ((uint)index >= (uint)operations.Length)
                return false;
            var operation = operations[index];
            if (operation.NodeType != ExpressionType.Call
                || operation.Symbol is not MethodInfo arrayAggMethod
                || arrayAggMethod.DeclaringType != typeof(PostgresFunctions)
                || arrayAggMethod.Name != nameof(PostgresFunctions.array_agg)
                || !operation.HasCallReceiver
                || operation.CallOperands is not { Length: 2 } arrayAggOperands
                || arrayAggMethod.GetParameters().Length != 1)
                return false;
            method = arrayAggMethod;
            operands = arrayAggOperands;
            return true;
        }
    }

    private static bool TryCompileLiteralNullComparison(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, ExpressionType operation, bool emit)
    {
        var end = cursor;
        var left = end.Next(program);
        if (!CanContainLiteralNull(left))
            return false;
        var leftStart = end;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, left, out var leftOps))
            return false;
        var right = end.Next(program);
        var rightStart = end;
        var leftNull = IsNull(leftOps[0]);
        // Most comparisons have no null operand. Inspect the right literal before
        // decoding it, but retain the complete operand boundary for the caller.
        var peek = rightStart;
        var rightNull = right.Kind == RawShapeTokenKind.Node && right.Bits == (int)ExpressionType.Constant
            && peek.Next(program) is { Kind: RawShapeTokenKind.Constant, Payload: null };
        if (leftNull == rightNull)
            return false;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, right, out _))
            return false;
        var value = leftNull ? right : left;
        if (value.Payload is not Type type || TypeFacts.IsTupleLike(type))
            return false;
        var valueStart = leftNull ? rightStart : leftStart;
        if (!TryCompileAliasedIntegral(visitor, analysis, program, ref valueStart, value, emit, admitNullable: true)
            && !Compile(visitor, analysis, program, ref valueStart, value, false, emit))
            return false;
        cursor = end;
        if (emit)
            visitor.Builder!.Append(visitor.Kw(operation == ExpressionType.Equal ? " is null" : " is not null"));
        return true;

        static bool IsNull(IrOperation operand)
            => operand.Operand is { Kind: IrOperandKind.Literal, LiteralValue: null };

        static bool CanContainLiteralNull(RawShapeToken node)
            => node.Payload is Type type && (!type.IsValueType || Nullable.GetUnderlyingType(type) is not null);
    }

    private static bool TryCompileDynamicValue(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        var end = cursor;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var operations)
            || !TryRenderDynamicStoreFact(visitor, analysis, operations, operations[0], false, out var sql))
            return false;
        cursor = end;
        if (emit)
        {
            visitor.Builder!.Append(sql);
            if (operations[0].Symbol is MethodInfo && operations[0].CallOperands is [_, var key])
                visitor.ColumnName = operations[key].Operand.LiteralValue as string;
            QueryIrDiagnostics.OnDecodedSqlCallEmitted(analysis.CommandRef, analysis);
        }
        return true;
    }

    private static bool TryCompileMembership(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        if (analysis.CommandRef.Prep is not { } prep)
            return false;
        InValuesRefreshRuntime.PreparedMembership membership = default;
        var position = cursor.Index - 1;
        var prepared = prep.WhereValueRuntime?.TryGetPreparedMembership(program, position, out membership) == true
            || prep.PreWhereValueRuntime?.TryGetPreparedMembership(program, position, out membership) == true;
        var end = cursor;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var operations)
            || operations[0] is not { Symbol: MethodInfo method, CallOperands: { } operands })
            return false;
        var enumerable = method.DeclaringType == typeof(Enumerable) && method.Name == nameof(Enumerable.Contains)
            && !operations[0].HasCallReceiver && operands.Length == 2;
        var global = method.DeclaringType == typeof(ClickHouseFunctions)
            && method.Name == nameof(ClickHouseFunctions.global_in)
            && operations[0].HasCallReceiver && operands.Length == 3;
        var common = global
            || (method.DeclaringType == typeof(CommonFunctions)
                && method.Name is nameof(CommonFunctions.@in) or nameof(CommonFunctions.not_in)
                && operations[0].HasCallReceiver && operands.Length == 3);
        if (!enumerable && !common)
            return false;
        if (global && !visitor.Dialect.SupportsGlobalPredicates)
            throw new NotSupportedException("The GLOBAL IN predicate is not supported by this provider.");
        var column = operations[operands[1]];
        var negated = common && !global && method.Name == nameof(CommonFunctions.not_in);
        if (global && !prepared
            && TryCompileGlobalInSubquery(visitor, analysis, operations, operands, column, emit))
        {
            cursor = end;
            return true;
        }
        if (!prepared && analysis.CommandRef.Cache)
            return false;
        if (!prepared)
        {
            // An explicitly uncached clause owns this collection evaluation. Never
            // take this path on a keyed command or during the dry validation pass.
            var collectionOperand = global ? operands[2] : operands[0];
            if (!(enumerable || global) || !TryGetCaptureSlot(operations, collectionOperand, out var slot)
                || (uint)slot >= (uint)analysis.Captures.Length
                || method.GetGenericArguments() is not [var elementType] || TypeFacts.IsTupleFamily(elementType)
                || !typeof(System.Collections.IEnumerable).IsAssignableFrom(analysis.Captures[slot].ValueType)
                || column.Operand.Kind != IrOperandKind.Column
                || !TryRenderPureOperand(visitor, operations, column, out var unkeyedColumn))
                return false;

            cursor = end;
            if (emit)
            {
                var cache = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
                var values = cache.ReadSlot(analysis, slot, visitor.QueryProvider);
                InValuesTranslator.RenderPreparedScalar(visitor, unkeyedColumn, elementType,
                    InValues.Partition(values), analysis.Captures[slot], null, negated, enumerable, global);
                QueryIrDiagnostics.OnDecodedSqlCallEmitted(analysis.CommandRef, analysis);
            }
            return true;
        }
        if (membership.Partition.Tuple is { } tuple)
        {
            if (visitor.Dialect.Tuple is not { } renderer
                || column.ResultType != membership.ElementType || !TypeFacts.IsTupleLike(column.ResultType))
                return false;
            var fields = column.NodeType switch
            {
                ExpressionType.New => column.ConstructorOperands,
                ExpressionType.Call when !column.HasCallReceiver
                    && column.Symbol is MethodInfo { DeclaringType: var owner, Name: nameof(Tuple.Create) }
                    && owner == typeof(Tuple) => column.CallOperands,
                _ => null,
            };
            if (fields is null || fields.Length != tuple.Arity)
                return false;
            var lhs = new string[fields.Length];
            var types = new Type[fields.Length];
            for (var i = 0; i < fields.Length; i++)
            {
                var field = operations[fields[i]];
                types[i] = field.ResultType;
                if (!TryRenderPureOperand(visitor, operations, field, out lhs[i]))
                    return false;
            }
            cursor = end;
            if (emit)
            {
                InValuesTranslator.RenderPreparedTuple(visitor, renderer, tuple, lhs, types,
                    membership.ElementType, membership.Capture, membership.Computed, negated, global);
                QueryIrDiagnostics.OnDecodedSqlCallEmitted(analysis.CommandRef, analysis);
            }
            return true;
        }
        if (TypeFacts.IsTupleFamily(membership.ElementType))
            return false;
        if (column.Operand.Kind != IrOperandKind.Column
            || !TryRenderPureOperand(visitor, operations, column, out var sql))
            return false;

        cursor = end;
        if (emit)
        {
            InValuesTranslator.RenderPreparedScalar(visitor, sql, membership.ElementType, membership.Partition,
                membership.Capture, membership.Computed, negated, enumerable, global);
            QueryIrDiagnostics.OnDecodedSqlCallEmitted(analysis.CommandRef, analysis);
        }
        return true;
    }

    // #588 (FU-C6): the ClickHouse global_in subquery overload. Its operand arrives as a
    // registry index (ReferencedQueries[key]) behind an optional conversion, and no prepared
    // membership exists for it (InValues excludes QueryCommand operands), so the value-list
    // paths above can never claim it. Only the in-scope shape is compiled here: a single
    // Column left operand in predicate context (the caller is the predicate dispatch, and
    // TryEmitFromCursor refuses parameter mode); every other shape returns false and keeps
    // the authored fallback. Rendering mirrors the authored subquery branch: the subquery
    // text is produced by SqlBuilder over the shared options and tracked as a fragment, so
    // parameter occurrences inside it stay relocatable for the template capture.
    private static bool TryCompileGlobalInSubquery(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int[] operands, IrOperation column, bool emit)
    {
        if (operations[0].Symbol is not MethodInfo method
            || method.GetParameters() is not [_, var valuesParameter]
            || !typeof(QueryCommand).IsAssignableFrom(valuesParameter.ParameterType))
            return false;
        var subqueryOperand = operations[operands[2]];
        if (subqueryOperand.NodeType == ExpressionType.Convert
            && subqueryOperand.ChildIndex is int converted)
            subqueryOperand = operations[converted];
        if (subqueryOperand.NodeType != ExpressionType.Index
            || subqueryOperand.LookupKeyIndex is not int keyIndex
            || operations[keyIndex].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: int queryIndex }
            || analysis.CommandRef.ReferencedQueries is not { } referenced
            || (uint)queryIndex >= (uint)referenced.Count)
            return false;
        var subquery = referenced[queryIndex];
        if (!operations[operands[2]].ResultType.IsInstanceOfType(subquery)
            || column.Operand.Kind != IrOperandKind.Column
            || !TryRenderPureOperand(visitor, operations, column, out var columnSql))
            return false;
        if (!emit)
            return true;
        var subquerySql = new SqlBuilder(visitor.Options).MakeSelect(subquery);
        if (subquerySql is null)
            return false;
        using var inVisitor = new BaseExpressionVisitor(visitor.Options with { Dim = 0 });
        inVisitor.Builder!.Append(columnSql);
        inVisitor.Builder.Append(" global in (");
        inVisitor.AppendSql(subquerySql);
        inVisitor.Builder.Append(')');
        var predicate = inVisitor.ToString();
        var rendered = visitor.Dialect.MakeBooleanPredicate(predicate, visitor.IsPredicateContext);
        visitor.AppendTransformed(rendered, predicate, inVisitor.Recorder);
        QueryIrDiagnostics.OnDecodedSqlCallEmitted(analysis.CommandRef, analysis);
        return true;
    }

    private static bool TryGetCaptureSlot(IrOperation[] operations, int operand, out int slot)
    {
        slot = -1;
        while (true)
        {
            var operation = operations[operand];
            if (operation.Operand is { Kind: IrOperandKind.CaptureSlot, SlotIndex: var index })
            {
                slot = index;
                return true;
            }
            if (operation.ChildIndex is not int child
                || operation.Symbol is not (PropertyInfo { GetMethod.IsStatic: false } or FieldInfo { IsStatic: false }))
                return false;
            operand = child;
        }
    }

    private static bool TryCompileLookup(BaseExpressionVisitor visitor, QueryAnalysis analysis, PackedShapeTokens program,
        ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        if (analysis.CommandRef.Prep is not { } prep)
            return false;
        var position = cursor.Index - 1;
        InValuesRefreshRuntime.PreparedLookup lookup = default;
        if (!(prep.WhereValueRuntime?.TryGetPreparedLookup(program, position, out lookup) == true
            || prep.PreWhereValueRuntime?.TryGetPreparedLookup(program, position, out lookup) == true)
            || lookup.Entries.Count == 0 || lookup.Binding is null || node.Payload is not Type type)
            return false;

        var end = cursor;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var operations))
            return false;
        var root = operations[0];
        var keyIndex = root.Symbol is MethodInfo { Name: "get_Item" } && root.HasCallReceiver
            && root.CallOperands is [_, var callKey] ? callKey : root.LookupKeyIndex;
        if (keyIndex is not int key
            || operations[key].Operand.Kind != IrOperandKind.Column
            || !TryRenderPureOperand(visitor, operations, operations[key], out var keySql))
            return false;

        cursor = end;
        if (emit)
        {
            DictionaryLookupTranslator.EmitPreparedLookup(visitor, keySql, type, lookup.Entries, lookup.Binding);
            QueryIrDiagnostics.OnDecodedSqlCallEmitted(analysis.CommandRef, analysis);
        }
        return true;
    }

    private static bool TryCompileTupleComparison(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, string infix, bool emit)
    {
        var end = cursor;
        var first = end.Next(program);
        if (first.Payload is not Type type || !TypeFacts.IsTupleLike(type)
            || !IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, first, out var left))
            return false;
        var second = end.Next(program);
        if (second.Payload is not Type other || other != type
            || !IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, second, out var right)
            || !TryRenderTuple(visitor, left, left[0], out var leftSql, directComparison: true, analysis: analysis)
            || !TryRenderTuple(visitor, right, right[0], out var rightSql, directComparison: true, analysis: analysis))
            return false;

        cursor = end;
        if (emit)
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(leftSql).Append(infix).Append(rightSql);
        }
        return true;
    }

    private static bool TryRenderDecodedStringLikePredicate(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation call, out string sql, bool emit)
    {
        sql = "";
        if (call.Symbol is MethodInfo { DeclaringType: var declaring } stringMethod
            && declaring == typeof(string) && call.HasCallReceiver
            && call.CallOperands is { Length: 2 or 3 } operands)
        {
            LikePosition? position = stringMethod.Name switch
            {
                nameof(string.StartsWith) => LikePosition.StartsWith,
                nameof(string.EndsWith) => LikePosition.EndsWith,
                nameof(string.Contains) => LikePosition.Contains,
                _ => null
            };
            if (position is null || operations[operands[1]].ResultType != typeof(string))
                return false;
            var ordinal = operands.Length == 3;
            var ignoreCase = false;
            if (ordinal)
            {
                if (operations[operands[2]].Operand is not { Kind: IrOperandKind.Literal,
                        LiteralValue: StringComparison comparison }
                    || comparison is not (StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase)
                    || !visitor.Dialect.SupportsOrdinalComparison)
                    return false;
                ignoreCase = comparison == StringComparison.OrdinalIgnoreCase;
                if (!ignoreCase && !visitor.Dialect.SupportsOrdinalLike)
                    return false;
            }
            if (!emit)
                return ValidateLikeOperand(operands[0]) && ValidateLikeOperand(operands[1]);
            if (!TryRenderDecodedLikeOperand(visitor, analysis, operations, operands[0], ordinal, out var receiver)
                || !TryRenderStringArgument(visitor, analysis, operations, operands[1], position, out var pattern, out var escaped))
                return false;
            sql = StringFunctionTranslator.RenderStringLike(visitor, receiver, pattern, escaped, ordinal, ignoreCase);
            return true;
        }
        if (call.Symbol is MethodInfo { DeclaringType: var commonOwner, Name: nameof(CommonFunctions.like) } likeMethod
            && commonOwner == typeof(CommonFunctions) && call.HasCallReceiver
            && call.CallOperands is { Length: 3 or 4 } like)
        {
            var escapeClause = "";
            if (like.Length == 4)
            {
                var literal = operations[like[3]].Operand;
                if (literal.Kind != IrOperandKind.Literal || literal.LiteralValue is not (string or char))
                    return false;
                escapeClause = visitor.Dialect.MakeLikeEscape(literal.LiteralValue.ToString()!, visitor.KeywordCase);
            }
            if (!emit)
                return ValidateLikeOperand(like[1]) && ValidateLikeOperand(like[2]);
            if (!TryRenderDecodedLikeOperand(visitor, analysis, operations, like[1], false, out var value)
                || !TryRenderStringArgument(visitor, analysis, operations, like[2], null, out var likePattern, out _))
                return false;
            sql = visitor.Dialect.MakeBooleanPredicate(
                $"{value} {visitor.Kw("like")} {likePattern}{escapeClause}", visitor.IsPredicateContext);
            return true;
        }
        return false;

        bool ValidateLikeOperand(int operandIndex)
        {
            if (TryReadDecodedStringConstructor(operations, operandIndex, out _, out var countIndex))
                return ValidateDecodedStringConstructorCount(visitor, analysis, operations, countIndex);
            return ValidateDecodedStringConstructorCount(visitor, analysis, operations, operandIndex);
        }
    }

    private static bool TryRenderPureCallOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, bool predicate, bool emit, out string sql)
    {
        var call = operations[0];
        if (call.Symbol is MethodInfo { DeclaringType: var anyAllOwner, Name: var anyAllName } anyAllMethod
            && anyAllOwner == typeof(PostgresFunctions)
            && anyAllName is nameof(PostgresFunctions.any) or nameof(PostgresFunctions.all)
            && call.CallOperands is { } anyAllArguments
            && TryRenderDecodedPostgresAnyAll(visitor, analysis, operations, anyAllMethod, anyAllArguments, out sql, out _, validateOnly: !emit))
            return true;
        if (call.Symbol is MethodInfo spatialMethod
            && ScalarFunctionTranslator.ResolveSpatialMethod(spatialMethod) is not null
            && TryRenderDecodedSpatialCall(visitor, analysis, operations, call, emit, out sql))
            return true;
        if (!predicate && call.Symbol is MethodInfo { DeclaringType: var joinOwner, Name: nameof(string.Join), IsStatic: true }
            && joinOwner == typeof(string)
            && TryRenderDecodedStringJoin(visitor, analysis, operations, call, out sql, validateOnly: !emit))
            return true;
        if (!predicate && (TryRenderDecodedFormat(visitor, operations, call, out sql)
            || TryRenderFormattedToString(visitor, operations, call, out sql)))
            return true;
        if (predicate && call.Symbol is MethodInfo { DeclaringType: var nullSafeOwner } nullSafeMethod
            && typeof(CommonFunctions).IsAssignableFrom(nullSafeOwner)
            && nullSafeMethod.Name is nameof(CommonFunctions.is_distinct_from) or nameof(CommonFunctions.is_not_distinct_from)
            && call.HasCallReceiver
            && call.CallOperands is [_, var nullSafeLeft, var nullSafeRight]
            && TryRenderDecodedNullSafeComparison(visitor, analysis, operations, nullSafeMethod,
                nullSafeLeft, nullSafeRight, out sql, emit))
            return true;
        if (predicate && call.Symbol is MethodInfo { DeclaringType: var fullTextOwner } fullTextMethod
            && fullTextOwner == typeof(CommonFunctions)
            && fullTextMethod.Name is nameof(CommonFunctions.contains) or nameof(CommonFunctions.freetext)
            && !fullTextMethod.IsStatic && call.HasCallReceiver
            && call.CallOperands is { Length: >= 1 } fullTextArguments
            && TryRenderDecodedProviderScalarCall(visitor, analysis, operations, fullTextMethod, fullTextArguments,
                out sql, validateOnly: !emit, requireBatchedScalarCatalog: true))
            return true;
        if (predicate && TryRenderDecodedStringLikePredicate(visitor, analysis, operations, call, out sql, emit))
            return true;
        if (predicate && TryRenderStringNullOrEmpty(visitor, analysis, operations, call, out sql, emit))
            return true;
        if (call.Symbol is MethodInfo { DeclaringType: var type } && type == typeof(string)
            && TryRenderOrdinalComparison(visitor, analysis, operations, call, predicate, out sql, emit))
            return true;
        if (call.Symbol is MethodInfo { DeclaringType: var owner } && owner == typeof(Regex))
        {
            if (predicate == (call.ResultType == typeof(bool)))
                return TryRenderRegex(visitor, analysis, operations, call, out sql, emit);
        }
        else if (!predicate)
            return TryRenderScalarCall(visitor, operations, call, out sql, analysis, emit,
                allowDecodedProviderScalar: true);

        sql = "";
        return false;
    }

    private static bool TryRenderOrdinalComparison(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, IrOperation call, bool predicate, out string sql, bool emit = true)
    {
        sql = "";
        if (!visitor.Dialect.SupportsOrdinalComparison || call.Symbol is not MethodInfo method
            || call.CallOperands is not { Length: 2 or 3 } operands)
            return false;
        var equals = method.Name == nameof(string.Equals);
        if (equals != predicate || (!equals && (call.HasCallReceiver || method.Name switch
            {
                nameof(string.CompareOrdinal) => operands.Length != 2,
                nameof(string.Compare) => operands.Length != 3,
                _ => true,
            })))
            return false;
        var ignoreCase = false;
        if (operands.Length == 3)
        {
            if (operations[operands[2]].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: StringComparison comparison }
                || comparison is not (StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase))
                return false;
            ignoreCase = comparison == StringComparison.OrdinalIgnoreCase;
        }
        if (!Render(operands[0], out var left) || !Render(operands[1], out var right))
            return false;
        sql = StringFunctionTranslator.RenderOrdinalComparison(visitor, left, right, ignoreCase, equals);
        return true;

        bool Render(int operandIndex, out string fragment)
        {
            fragment = "";
            var operand = operations[operandIndex];
            if (operand.ResultType != typeof(string))
                return false;
            if (operand.Operand.Kind == IrOperandKind.Literal)
                return TryRenderPureOperand(visitor, operations, operand, out fragment);
            var previous = visitor.SuppressColumnCollation;
            visitor.SuppressColumnCollation = true;
            try
            {
                if (!emit && TryReadDecodedStringConstructor(operations, operandIndex, out _, out var countIndex))
                    return ValidateDecodedStringConstructorCount(visitor, analysis, operations, countIndex);
                return TryRenderDecodedString(visitor, operations, operand, true, out fragment)
                    || TryRenderDecodedStringConstructorCount(visitor, analysis, operations, operandIndex, out fragment);
            }
            finally
            {
                visitor.SuppressColumnCollation = previous;
            }
        }
    }

    private static bool TryCompileValueTypeConstructorOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        var end = cursor;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var operations)
            || operations.Length == 0
            || operations[0].NodeType != ExpressionType.New
            || operations[0].Symbol is not ConstructorInfo constructor
            || operations[0].ResultType == typeof(string)
            || !operations[0].ResultType.IsValueType
            || TypeFacts.IsTupleLike(operations[0].ResultType)
            || constructor.DeclaringType != operations[0].ResultType
            || !TryReadDecodedStableValue(operations, 0, out var value))
            return false;
        cursor = end;
        if (emit)
            visitor.EmitPreparedFoldedParameter(value, stable: true, source: null);
        return true;
    }

    private static bool TryCompileStringConstructorOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        var end = cursor;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var operations)
            || !TryReadDecodedStringConstructor(operations, 0, out var character, out var countIndex))
            return false;
        if (!emit)
        {
            if (!ValidateDecodedStringConstructorCount(visitor, analysis, operations, countIndex))
                return false;
            cursor = end;
            return true;
        }
        if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, countIndex, out var count))
            return false;
        cursor = end;
        visitor.NeedAliasForColumn = true;
        visitor.Builder!.Append(visitor.Dialect.MakeRepeat(
            visitor.RenderStringLiteral(character), count));
        return true;
    }

    private static bool TryRenderDecodedStringConstructor(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql)
    {
        sql = "";
        if (!TryReadDecodedStringConstructor(operations, operandIndex, out var character, out var countIndex)
            || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, countIndex, out var count))
            return false;
        sql = visitor.Dialect.MakeRepeat(visitor.RenderStringLiteral(character), count);
        return true;
    }

    private static bool TryReadDecodedStringConstructor(IrOperation[] operations, int rootIndex,
        out string character, out int countIndex)
    {
        character = "";
        countIndex = -1;
        if ((uint)rootIndex >= (uint)operations.Length)
            return false;
        var root = operations[rootIndex];
        if (root.NodeType != ExpressionType.New
            || root.ResultType != typeof(string)
            || root.Symbol is not ConstructorInfo constructor
            || constructor.DeclaringType != typeof(string)
            || constructor.GetParameters() is not [var characterParameter, var countParameter]
            || characterParameter.ParameterType != typeof(char)
            || countParameter.ParameterType != typeof(int)
            || root.ConstructorOperands is not [var characterIndex, var count]
            || (uint)characterIndex >= (uint)operations.Length
            || (uint)count >= (uint)operations.Length
            || operations[count].ResultType != typeof(int))
            return false;
        var charOperation = operations[characterIndex];
        if (charOperation.NodeType != ExpressionType.Constant
            || charOperation.Operand is not { Kind: IrOperandKind.Literal, LiteralValue: var literal })
            return false;
        if (literal is char c)
            character = c.ToString();
        else if (literal is string s)
            character = s;
        else
            return false;
        countIndex = count;
        return true;
    }

    private static bool ValidateDecodedStringConstructorCount(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex)
    {
        if ((uint)operandIndex >= (uint)operations.Length)
            return false;
        var operation = operations[operandIndex];
        if (analysis.FindComputedSource(operation.InstructionIndex) is { } computed)
            return InvocationSlotBinder.TryResolveSourceHandles(computed, analysis.Captures, analysis.Handles, out _);
        if (TryGetDecodedCapturedMemberChainSlot(analysis, operations, operandIndex, out _))
            return true;
        if (TryGetDecodedStringConstructorArithmetic(operation, out var left, out var right, out _))
            return ValidateDecodedStringConstructorCount(visitor, analysis, operations, left)
                && ValidateDecodedStringConstructorCount(visitor, analysis, operations, right);
        if (HasDecodedStringConstructorDynamicOperand(analysis, operations, operandIndex))
            return false;
        using var validation = visitor.Clone();
        return TryRenderDecodedMapLambdaBody(validation, analysis, operations, operandIndex, out _, emit: false);
    }

    private static bool TryRenderDecodedStringConstructorCount(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex, out string sql, bool emit = true)
    {
        sql = "";
        if ((uint)operandIndex >= (uint)operations.Length)
            return false;
        var operation = operations[operandIndex];
        if (analysis.FindComputedSource(operation.InstructionIndex) is { } computed)
        {
            if (!InvocationSlotBinder.TryResolveSourceHandles(computed, analysis.Captures, analysis.Handles, out var handles))
                return false;
            if (!emit)
            {
                sql = "";
                return true;
            }
            if (!ReferenceEquals(visitor.QueryProvider, analysis.CommandRef)
                || !computed.TryEvaluate(analysis.CommandRef, handles, out var value))
                return false;
            using var child = visitor.Clone();
            child.EmitPreparedFoldedParameter(value, stable: false, computed);
            sql = child.ToString();
            return true;
        }
        if (TryGetDecodedCapturedMemberChainSlot(analysis, operations, operandIndex, out var captureSlot))
        {
            if (!emit)
            {
                sql = "";
                return true;
            }
            using var captureVisitor = visitor.Clone();
            new Operand(operation.ResultType, null, null, null, captureSlot).Emit(captureVisitor, analysis);
            sql = captureVisitor.ToString();
            return true;
        }
        if (TryRenderDecodedStaticMember(visitor, operation, out sql, emit))
            return true;
        if (operation.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && operation.OperatorMethod is null
            && operation.ChildIndex is int convertedIndex
            && (uint)convertedIndex < (uint)operations.Length)
        {
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, convertedIndex, out var converted, emit))
                return false;
            var convertedType = operations[convertedIndex].ResultType;
            sql = TypeFacts.TryGetNumericConversion(convertedType, operation.ResultType, out var numericTarget)
                ? $"{visitor.Kw("cast(")}{converted}{visitor.Kw(" as ")}{visitor.Dialect.MakeTypeName(numericTarget)})"
                : converted;
            return true;
        }
        if (TryRenderDecodedStringConstructor(visitor, analysis, operations, operandIndex, out sql))
            return true;
        if (TryGetDecodedStringConstructorArithmetic(operation, out var left, out var right, out var infix))
        {
            if (!TryRenderDecodedStringConstructorCount(visitor, analysis, operations, left, out var leftSql, emit)
                || !TryRenderDecodedStringConstructorCount(visitor, analysis, operations, right, out var rightSql, emit))
                return false;
            sql = $"({leftSql}{infix}{rightSql})";
            return true;
        }
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && (TryRenderDecodedFormat(visitor, operations, operation, out sql, analysis)
                || TryRenderFormattedToString(visitor, operations, operation, out sql, analysis)))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && TryRenderRegex(visitor, analysis, operations, operation, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && TryRenderDecodedCollateCall(visitor, analysis, operations, operation, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var jsonAggregateOwner } jsonAggregateMethod
            && jsonAggregateOwner == typeof(PostgresFunctions)
            && !jsonAggregateMethod.IsStatic
            && (jsonAggregateMethod.Name is nameof(PostgresFunctions.json_agg)
                    or nameof(PostgresFunctions.jsonb_agg)
                    or nameof(PostgresFunctions.json_object_agg)
                    or nameof(PostgresFunctions.jsonb_object_agg))
            && operation.CallOperands is { Length: 2 or 3 } jsonAggregateArguments
            && TryRenderDecodedPostgresJsonAggregate(visitor, analysis, operations, jsonAggregateMethod,
                jsonAggregateArguments, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var jsonbSetLaxOwner, Name: nameof(PostgresFunctions.jsonb_set_lax) } jsonbSetLaxMethod
            && jsonbSetLaxOwner == typeof(PostgresFunctions)
            && !jsonbSetLaxMethod.IsStatic
            && jsonbSetLaxMethod.GetParameters().Length == 5
            && operation.CallOperands is [_, var jsonbSetLaxDocument, var jsonbSetLaxPath,
                var jsonbSetLaxValue, var jsonbSetLaxCreate, var jsonbSetLaxTreatment]
            && TryRenderDecodedPostgresJsonbSetLax(visitor, analysis, operations, jsonbSetLaxMethod,
                jsonbSetLaxDocument, jsonbSetLaxPath, jsonbSetLaxValue, jsonbSetLaxCreate, jsonbSetLaxTreatment,
                out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var jsonbSetOwner } jsonbSetMethod
            && jsonbSetOwner == typeof(PostgresFunctions)
            && !jsonbSetMethod.IsStatic
            && (jsonbSetMethod.Name is nameof(PostgresFunctions.jsonb_set)
                    or nameof(PostgresFunctions.jsonb_insert))
            && jsonbSetMethod.GetParameters().Length is 3 or 4
            && operation.CallOperands is { Length: 4 or 5 } jsonbSetArguments
            && TryRenderDecodedPostgresJsonbSetInsert(visitor, analysis, operations, jsonbSetMethod,
                jsonbSetArguments, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var jsonOperatorOwner } jsonOperatorMethod
            && jsonOperatorOwner == typeof(PostgresFunctions)
            && !jsonOperatorMethod.IsStatic
            && (jsonOperatorMethod.Name is nameof(PostgresFunctions.jsonb_delete)
                    or nameof(PostgresFunctions.json_concat))
            && operation.CallOperands is [_, var jsonOperatorLeft, var jsonOperatorRight]
            && TryRenderDecodedPostgresJsonOperator(visitor, analysis, operations, jsonOperatorMethod,
                jsonOperatorLeft, jsonOperatorRight, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var jsonBuilderOwner } jsonBuilderMethod
            && jsonBuilderOwner == typeof(PostgresFunctions)
            && !jsonBuilderMethod.IsStatic
            && (jsonBuilderMethod.Name is nameof(PostgresFunctions.json_build_array)
                    or nameof(PostgresFunctions.jsonb_build_array)
                    or nameof(PostgresFunctions.json_build_object)
                    or nameof(PostgresFunctions.jsonb_build_object)
                    or nameof(PostgresFunctions.json_array)
                    or nameof(PostgresFunctions.jsonb_array))
            && operation.CallOperands is [_, var jsonBuilderArray]
            && TryRenderDecodedPostgresJsonArrayBuilder(visitor, analysis, operations,
                jsonBuilderMethod, jsonBuilderArray, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var jsonScalarOwner } jsonScalarMethod
            && jsonScalarOwner == typeof(PostgresFunctions)
            && !jsonScalarMethod.IsStatic
            && (jsonScalarMethod.Name is nameof(PostgresFunctions.to_json)
                    or nameof(PostgresFunctions.to_jsonb)
                    or nameof(PostgresFunctions.json_typeof)
                    or nameof(PostgresFunctions.jsonb_typeof)
                    or nameof(PostgresFunctions.jsonb_strip_nulls)
                    or nameof(PostgresFunctions.jsonb_pretty)
                    or nameof(PostgresFunctions.json_scalar)
                    or nameof(PostgresFunctions.row_to_json)
                    or nameof(PostgresFunctions.json_cast)
                    or nameof(PostgresFunctions.json)
                    or nameof(PostgresFunctions.json_serialize)
                    or nameof(PostgresFunctions.jsonpath))
            && operation.CallOperands is [_, var jsonScalarValue]
            && TryRenderDecodedPostgresJsonScalarFunction(visitor, analysis, operations,
                jsonScalarMethod, jsonScalarValue, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var jsonPathOwner } jsonPathMethod
            && jsonPathOwner == typeof(PostgresFunctions)
            && !jsonPathMethod.IsStatic
            && (jsonPathMethod.Name is nameof(PostgresFunctions.jsonb_path_query_first)
                    or nameof(PostgresFunctions.jsonb_path_query_array)
                    or nameof(PostgresFunctions.json_value)
                    or nameof(PostgresFunctions.json_query))
            && operation.CallOperands is [_, var jsonPathDocument, var jsonPathText]
            && TryRenderDecodedPostgresJsonPathFunction(visitor, analysis, operations, jsonPathMethod,
                jsonPathDocument, jsonPathText, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var jsonPathTzOwner } jsonPathTzMethod
            && jsonPathTzOwner == typeof(PostgresFunctions)
            && !jsonPathTzMethod.IsStatic
            && (jsonPathTzMethod.Name is nameof(PostgresFunctions.jsonb_path_query_array_tz)
                    or nameof(PostgresFunctions.jsonb_path_query_first_tz))
            && operation.CallOperands is [_, var jsonPathTzDocument, var jsonPathTzText, var jsonPathTzVariables, var jsonPathTzSilent]
            && TryRenderDecodedPostgresJsonPathTz(visitor, analysis, operations, jsonPathTzMethod,
                jsonPathTzDocument, jsonPathTzText, jsonPathTzVariables, jsonPathTzSilent, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.array_element), DeclaringType: var arrayElementOwner } arrayElementMethod
            && (arrayElementOwner == typeof(PostgresFunctions) || arrayElementOwner == typeof(PostgresArrayElementExtensions))
            && operation.CallOperands is { Length: >= 3 and <= 8 } arrayElementArguments
            && (arrayElementMethod.IsStatic ? !operation.HasCallReceiver : operation.HasCallReceiver)
            && TryRenderDecodedPostgresArrayElement(visitor, analysis, operations,
                arrayElementMethod, arrayElementArguments, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var arrayToJsonOwner, Name: nameof(PostgresFunctions.array_to_json) } arrayToJsonMethod
            && arrayToJsonOwner == typeof(PostgresFunctions)
            && !arrayToJsonMethod.IsStatic
            && operation.CallOperands is [_, var arrayToJsonOperand]
            && TryRenderDecodedPostgresArrayToJson(visitor, analysis, operations,
                arrayToJsonMethod, arrayToJsonOperand, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var postgresArrayOwner } postgresArrayMethod
            && postgresArrayOwner == typeof(PostgresFunctions)
            && !postgresArrayMethod.IsStatic
            && (postgresArrayMethod.Name is nameof(PostgresFunctions.cardinality)
                    or nameof(PostgresFunctions.array_length)
                    or nameof(PostgresFunctions.array_ndims)
                    or nameof(PostgresFunctions.array_lower)
                    or nameof(PostgresFunctions.array_upper)
                    or nameof(PostgresFunctions.array_to_string)
                    or nameof(PostgresFunctions.array_position)
                    or nameof(PostgresFunctions.array_append)
                    or nameof(PostgresFunctions.array_prepend)
                    or nameof(PostgresFunctions.array_cat)
                    or nameof(PostgresFunctions.array_remove)
                    or nameof(PostgresFunctions.array_replace)
                    or nameof(PostgresFunctions.array_fill)
                    or nameof(PostgresFunctions.array_dims)
                    or nameof(PostgresFunctions.array_positions)
                    or nameof(PostgresFunctions.array_shuffle)
                    or nameof(PostgresFunctions.array_sample)
                    or nameof(PostgresFunctions.trim_array)
                    or nameof(PostgresFunctions.string_to_array))
            && operation.CallOperands is { Length: 2 or 3 or 4 } postgresArrayArguments
            && TryRenderDecodedPostgresArrayFunction(visitor, analysis, operations,
                postgresArrayMethod, postgresArrayArguments, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var clickHouseArrayOwner } clickHouseArrayMethod
            && clickHouseArrayOwner == typeof(ClickHouseFunctions)
            && !clickHouseArrayMethod.IsStatic
            && (clickHouseArrayMethod.Name is nameof(ClickHouseFunctions.length)
                    or nameof(ClickHouseFunctions.has)
                    or nameof(ClickHouseFunctions.index_of)
                    or nameof(ClickHouseFunctions.has_any)
                    or nameof(ClickHouseFunctions.has_all)
                    or nameof(ClickHouseFunctions.starts_with)
                    or nameof(ClickHouseFunctions.ends_with)
                    or nameof(ClickHouseFunctions.has_substr)
                    or nameof(ClickHouseFunctions.array_distinct)
                    or nameof(ClickHouseFunctions.array_avg)
                    or nameof(ClickHouseFunctions.array_sum)
                    or nameof(ClickHouseFunctions.array_min)
                    or nameof(ClickHouseFunctions.array_max)
                    or nameof(ClickHouseFunctions.array_product)
                    or nameof(ClickHouseFunctions.count_equal)
                    or nameof(ClickHouseFunctions.array_sort)
                    or nameof(ClickHouseFunctions.array_reverse)
                    or nameof(ClickHouseFunctions.array_join)
                    or nameof(ClickHouseFunctions.array_string_concat)
                    or nameof(ClickHouseFunctions.split_by_char)
                    or nameof(ClickHouseFunctions.range)
                    or nameof(ClickHouseFunctions.array_enumerate)
                    or nameof(ClickHouseFunctions.array_cum_sum)
                    or nameof(ClickHouseFunctions.array_slice)
                    or nameof(ClickHouseFunctions.array_push_back)
                    or nameof(ClickHouseFunctions.array_element)
                    or nameof(ClickHouseFunctions.array_enumerate_dense)
                    or nameof(ClickHouseFunctions.array_zip)
                    or nameof(ClickHouseFunctions.array_difference)
                    or nameof(ClickHouseFunctions.array_compact)
                    or nameof(ClickHouseFunctions.array_pop_back)
                    or nameof(ClickHouseFunctions.array_pop_front)
                    or nameof(ClickHouseFunctions.array_push_front)
                    or nameof(ClickHouseFunctions.array_resize)
                    or nameof(ClickHouseFunctions.array_rotate_left)
                    or nameof(ClickHouseFunctions.array_rotate_right)
                    or nameof(ClickHouseFunctions.array_reverse_sort)
                    or nameof(ClickHouseFunctions.array_shingles)
                    or nameof(ClickHouseFunctions.array_with_constant)
                    or nameof(ClickHouseFunctions.array_jaccard_index)
                    or nameof(ClickHouseFunctions.array_similarity)
                    or nameof(ClickHouseFunctions.array_shift_left)
                    or nameof(ClickHouseFunctions.array_shift_right)
                    or nameof(ClickHouseFunctions.array_random_sample)
                    or nameof(ClickHouseFunctions.array_partial_sort)
                    or nameof(ClickHouseFunctions.array_remove)
                    or nameof(ClickHouseFunctions.array_top_k)
                    or nameof(ClickHouseFunctions.array_bottom_k)
                    or nameof(ClickHouseFunctions.array_transpose)
                    or nameof(ClickHouseFunctions.array_cum_sum_non_negative))
            && operation.CallOperands is { Length: >= 2 and <= 5 } clickHouseArrayArguments
            && TryRenderDecodedClickHouseArrayFunction(visitor, analysis, operations,
                clickHouseArrayMethod, clickHouseArrayArguments, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var dictionaryOwner } dictionaryMethod
            && dictionaryOwner == typeof(ClickHouseFunctions)
            && !dictionaryMethod.IsStatic
            && (dictionaryMethod.Name is nameof(ClickHouseFunctions.dict_get)
                    or nameof(ClickHouseFunctions.dict_get_or_default)
                    or nameof(ClickHouseFunctions.dict_get_or_null)
                    or nameof(ClickHouseFunctions.dict_get_all)
                    or nameof(ClickHouseFunctions.dict_get_descendants)
                    or nameof(ClickHouseFunctions.dict_has)
                    or nameof(ClickHouseFunctions.dict_get_hierarchy)
                    or nameof(ClickHouseFunctions.dict_get_children)
                    or nameof(ClickHouseFunctions.dict_is_in))
            && operation.CallOperands is { Length: >= 3 } dictionaryArguments
            && TryRenderDecodedClickHouseDictionary(visitor, analysis, operations,
                dictionaryMethod, dictionaryArguments, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var regionOwner } regionMethod
            && regionOwner == typeof(ClickHouseFunctions)
            && !regionMethod.IsStatic
            && (regionMethod.Name is nameof(ClickHouseFunctions.region_to_name)
                    or nameof(ClickHouseFunctions.region_to_city)
                    or nameof(ClickHouseFunctions.region_to_area)
                    or nameof(ClickHouseFunctions.region_to_district)
                    or nameof(ClickHouseFunctions.region_to_country)
                    or nameof(ClickHouseFunctions.region_to_continent)
                    or nameof(ClickHouseFunctions.region_to_top_continent)
                    or nameof(ClickHouseFunctions.region_to_population)
                    or nameof(ClickHouseFunctions.region_hierarchy)
                    or nameof(ClickHouseFunctions.region_in))
            && operation.CallOperands is { Length: >= 2 and <= 4 } regionArguments
            && TryRenderDecodedClickHouseRegion(visitor, analysis, operations, regionMethod, regionArguments, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var clickHouseJsonArgsOwner } clickHouseJsonArgsMethod
            && clickHouseJsonArgsOwner == typeof(ClickHouseFunctions)
            && !clickHouseJsonArgsMethod.IsStatic
            && (clickHouseJsonArgsMethod.Name is nameof(ClickHouseFunctions.json_key)
                    or nameof(ClickHouseFunctions.json_merge_patch))
            && operation.CallOperands is { } clickHouseJsonArgs
            && TryRenderDecodedClickHouseJsonExtractArgs(visitor, analysis, operations,
                clickHouseJsonArgsMethod, clickHouseJsonArgs, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var clickHouseJsonOwner } clickHouseJsonMethod
            && clickHouseJsonOwner == typeof(ClickHouseFunctions)
            && !clickHouseJsonMethod.IsStatic
            && (clickHouseJsonMethod.Name is nameof(ClickHouseFunctions.json_extract_string)
                    or nameof(ClickHouseFunctions.json_extract_raw)
                    or nameof(ClickHouseFunctions.json_type)
                    or nameof(ClickHouseFunctions.visit_param_extract_string)
                    or nameof(ClickHouseFunctions.visit_param_extract_raw)
                    or nameof(ClickHouseFunctions.simple_json_extract_string)
                    or nameof(ClickHouseFunctions.simple_json_extract_raw))
            && operation.CallOperands is [_, var clickHouseJsonLeft, var clickHouseJsonRight]
            && TryRenderDecodedClickHouseJsonExtractPlain(visitor, analysis, operations,
                clickHouseJsonMethod, clickHouseJsonLeft, clickHouseJsonRight, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var clickHouseJsonPathOwner } clickHouseJsonPathMethod
            && clickHouseJsonPathOwner == typeof(ClickHouseFunctions)
            && !clickHouseJsonPathMethod.IsStatic
            && (clickHouseJsonPathMethod.Name is nameof(ClickHouseFunctions.json_value)
                    or nameof(ClickHouseFunctions.json_query))
            && operation.CallOperands is [_, var clickHouseJsonPathLeft, var clickHouseJsonPathRight]
            && TryRenderDecodedClickHouseJsonExtractPath(visitor, analysis, operations,
                clickHouseJsonPathMethod, clickHouseJsonPathLeft, clickHouseJsonPathRight, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var clickHouseNativeJsonOwner } clickHouseNativeJsonMethod
            && clickHouseNativeJsonOwner == typeof(ClickHouseFunctions)
            && !clickHouseNativeJsonMethod.IsStatic
            && (clickHouseNativeJsonMethod.Name is nameof(ClickHouseFunctions.json_all_paths)
                    or nameof(ClickHouseFunctions.json_all_paths_with_types)
                    or nameof(ClickHouseFunctions.to_json_string)
                    or nameof(ClickHouseFunctions.json_dynamic_paths)
                    or nameof(ClickHouseFunctions.json_dynamic_paths_with_types)
                    or nameof(ClickHouseFunctions.json_shared_data_paths)
                    or nameof(ClickHouseFunctions.json_shared_data_paths_with_types))
            && operation.CallOperands is [_, var clickHouseNativeJsonArgument]
            && TryRenderDecodedClickHouseNativeJson(visitor, analysis, operations,
                clickHouseNativeJsonMethod, clickHouseNativeJsonArgument, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var xmlOwner } xmlMethod
            && xmlOwner == typeof(SqlServerFunctions)
            && (xmlMethod.Name is nameof(SqlServerFunctions.xml_value)
                    or nameof(SqlServerFunctions.xml_query))
            && operation.CallOperands is { } xmlArguments
            && TryRenderDecodedSqlServerXml(visitor, analysis, operations, xmlMethod,
                xmlArguments, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var textJsonOwner } textJsonMethod
            && textJsonOwner == typeof(SqlServerFunctions)
            && (textJsonMethod.Name is nameof(SqlServerFunctions.json_value)
                    or nameof(SqlServerFunctions.json_query)
                    or nameof(SqlServerFunctions.json_modify))
            && operation.CallOperands is { } textJsonArguments
            && TryRenderDecodedSqlServerTextJson(visitor, analysis, operations, textJsonMethod,
                textJsonArguments, out sql))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(string)
            && operation.HasCallReceiver
            && operation.Symbol is MethodInfo { DeclaringType: var jsonOwner } jsonMethod
            && jsonOwner == typeof(PostgresFunctions)
            && !jsonMethod.IsStatic
            && operation.CallOperands is [_, var jsonDocument, var jsonArgument])
        {
            if ((jsonMethod.Name is nameof(PostgresFunctions.json_get)
                    or nameof(PostgresFunctions.json_get_text)
                    or nameof(PostgresFunctions.json_get_path)
                    or nameof(PostgresFunctions.json_get_path_text))
                && TryRenderDecodedPostgresJsonAccess(visitor, analysis, operations, jsonMethod,
                    jsonDocument, jsonArgument, out sql))
                return true;
            if ((jsonMethod.Name is nameof(PostgresFunctions.json_extract_path)
                    or nameof(PostgresFunctions.json_extract_path_text)
                    or nameof(PostgresFunctions.jsonb_extract_path)
                    or nameof(PostgresFunctions.jsonb_extract_path_text))
                && TryRenderDecodedPostgresJsonExtractPath(visitor, analysis, operations, jsonMethod,
                    jsonDocument, jsonArgument, out sql))
                return true;
        }
        if (operation.NodeType == ExpressionType.Call
            && operation.ResultType == typeof(int)
            && operation.Symbol is MethodInfo { DeclaringType: var ordinalOwner } ordinalMethod
            && ordinalOwner == typeof(string)
            && (ordinalMethod.Name is nameof(string.Compare) or nameof(string.CompareOrdinal))
            && TryRenderOrdinalComparison(visitor, analysis, operations, operation, predicate: false, out sql, emit: true))
            return true;
        if (operation.NodeType == ExpressionType.Call
            && operation.HasCallReceiver
            && (TryRenderDecodedWindow(visitor, analysis, operations, operation, out sql)
                || TryRenderBoundPercentile(visitor, analysis, operations, operation, out sql)
                || TryRenderCapturedWindowSpecification(visitor, analysis, operations, operation, out sql)
                || TryRenderCapturedWindowKey(visitor, analysis, operations, operation, out sql)))
            return true;
        if (operation.NodeType == ExpressionType.MemberAccess
            && TryRenderInlineTupleElement(visitor, operations, operation, out sql, analysis))
            return true;
        if (operation.NodeType is ExpressionType.Call or ExpressionType.MemberAccess
            && TryRenderDynamicStoreFact(visitor, analysis, operations, operation, predicate: false, out sql))
            return true;
        return TryRenderDecodedMapLambdaBody(visitor, analysis, operations, operandIndex, out sql, emit);
    }

    private static bool TryGetDecodedCapturedMemberChainSlot(QueryAnalysis analysis, IrOperation[] operations,
        int operandIndex, out int captureSlot)
    {
        captureSlot = -1;
        if ((uint)operandIndex >= (uint)operations.Length)
            return false;
        var operation = operations[operandIndex];
        if (operation.Operand.Kind == IrOperandKind.CaptureSlot)
        {
            var directSlot = operation.Operand.SlotIndex;
            if (!IsValidDecodedCaptureSlot(analysis, directSlot))
                return false;
            var directCapture = analysis.Captures[directSlot];
            if (directCapture.ValueType != operation.ResultType
                || directCapture.Path is not { Length: > 0 } directPath
                || operation.Symbol is not null && !ReferenceEquals(directPath[^1], operation.Symbol))
                return false;
            captureSlot = directSlot;
            return true;
        }
        if (operation.NodeType != ExpressionType.MemberAccess
            || operation.Operand.Kind != IrOperandKind.None
            || operation.Symbol is null
            || operation.ChildIndex is not int child
            || !TryFindDecodedCaptureSlot(operations, child, out var slot)
            || !IsValidDecodedCaptureSlot(analysis, slot))
            return false;
        var capture = analysis.Captures[slot];
        if (capture.ValueType != operation.ResultType
            || capture.Path is not { Length: > 0 } path
            || !ReferenceEquals(path[^1], operation.Symbol))
            return false;
        captureSlot = slot;
        return true;
    }

    private static bool TryFindDecodedCaptureSlot(IrOperation[] operations, int operandIndex, out int slot)
    {
        slot = -1;
        while ((uint)operandIndex < (uint)operations.Length)
        {
            var operation = operations[operandIndex];
            if (operation.Operand.Kind == IrOperandKind.CaptureSlot)
            {
                slot = operation.Operand.SlotIndex;
                return true;
            }
            if (operation.NodeType != ExpressionType.MemberAccess
                || operation.Operand.Kind != IrOperandKind.None
                || operation.ChildIndex is not int child)
                break;
            operandIndex = child;
        }
        return false;
    }

    private static bool IsValidDecodedCaptureSlot(QueryAnalysis analysis, int slot)
        => (uint)slot < (uint)analysis.Captures.Length
            && (uint)slot < (uint)analysis.SlotSources.Length;

    private static bool TryGetDecodedStringConstructorArithmetic(IrOperation operation,
        out int left, out int right, out string infix)
    {
        left = -1;
        right = -1;
        infix = "";
        if (operation.OperatorMethod is not null || operation.HasConversion
            || operation.ResultType != typeof(int)
            || operation.ChildIndex is not int leftIndex || operation.RightChildIndex is not int rightIndex)
            return false;
        infix = operation.NodeType switch
        {
            ExpressionType.Add or ExpressionType.AddChecked => " + ",
            ExpressionType.Subtract or ExpressionType.SubtractChecked => " - ",
            ExpressionType.Multiply or ExpressionType.MultiplyChecked => " * ",
            ExpressionType.Divide => " / ",
            ExpressionType.Modulo => " % ",
            _ => "",
        };
        if (infix.Length == 0)
            return false;
        left = leftIndex;
        right = rightIndex;
        return true;
    }

    private static bool HasDecodedStringConstructorDynamicOperand(QueryAnalysis analysis,
        IrOperation[] operations, int operandIndex)
    {
        if ((uint)operandIndex >= (uint)operations.Length)
            return true;
        var operation = operations[operandIndex];
        if (operation.Operand.Kind is IrOperandKind.CaptureSlot or IrOperandKind.LambdaParameter
            || analysis.FindComputedSource(operation.InstructionIndex) is not null)
            return true;
        if (operation.ChildIndex is int child
            && HasDecodedStringConstructorDynamicOperand(analysis, operations, child))
            return true;
        if (operation.RightChildIndex is int right
            && HasDecodedStringConstructorDynamicOperand(analysis, operations, right))
            return true;
        if (operation.FalseChildIndex is int falseChild
            && HasDecodedStringConstructorDynamicOperand(analysis, operations, falseChild))
            return true;
        if (operation.LookupKeyIndex is int key
            && HasDecodedStringConstructorDynamicOperand(analysis, operations, key))
            return true;
        if (operation.CallOperands is { } callOperands)
            foreach (var operand in callOperands)
                if (HasDecodedStringConstructorDynamicOperand(analysis, operations, operand))
                    return true;
        if (operation.ConstructorOperands is { } constructorOperands)
            foreach (var operand in constructorOperands)
                if (HasDecodedStringConstructorDynamicOperand(analysis, operations, operand))
                    return true;
        if (operation.ArrayElements is { } elements)
            foreach (var element in elements)
                if (HasDecodedStringConstructorDynamicOperand(analysis, operations, element))
                    return true;
        return false;
    }

    private static bool TryReadDecodedStableValue(IrOperation[] operations, int operandIndex, out object? value)
    {
        value = null;
        if ((uint)operandIndex >= (uint)operations.Length)
            return false;
        var operation = operations[operandIndex];
        if (operation.NodeType == ExpressionType.Constant
            && operation.Operand is { Kind: IrOperandKind.Literal })
        {
            value = operation.Operand.LiteralValue;
            return true;
        }
        if (operation.NodeType != ExpressionType.New
            || operation.Symbol is not ConstructorInfo constructor
            || constructor.DeclaringType != operation.ResultType
            || !operation.ResultType.IsValueType
            || operation.ConstructorOperands is not { } operandIndices)
            return false;
        var parameters = constructor.GetParameters();
        if (parameters.Length != operandIndices.Length)
            return false;
        var arguments = new object?[operandIndices.Length];
        for (var i = 0; i < arguments.Length; i++)
        {
            if (!TryReadDecodedStableValue(operations, operandIndices[i], out arguments[i]))
                return false;
            if (arguments[i] is null)
            {
                if (parameters[i].ParameterType.IsValueType
                    && Nullable.GetUnderlyingType(parameters[i].ParameterType) is null)
                    return false;
                continue;
            }
            var targetType = Nullable.GetUnderlyingType(parameters[i].ParameterType)
                ?? parameters[i].ParameterType;
            if (!targetType.IsInstanceOfType(arguments[i]))
                return false;
        }
        try
        {
            value = constructor.Invoke(arguments);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryCompileComparisonOperand(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken operand,
        bool predicate, bool comparison, bool emit)
    {
        if (comparison && operand.Kind == RawShapeTokenKind.Node
            && operand.Payload is Type booleanWrapperType
            && (booleanWrapperType == typeof(object) || TypeFacts.IsBoolean(booleanWrapperType)))
        {
            var end = cursor;
            if (IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, operand, out var booleanOps))
            {
                var booleanIndex = 0;
                while (booleanIndex >= 0 && booleanOps[booleanIndex].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
                {
                    var conversion = booleanOps[booleanIndex];
                    if (conversion.OperatorMethod is not null || conversion.HasConversion
                        || (conversion.ResultType != typeof(bool) && conversion.ResultType != typeof(bool?)
                            && conversion.ResultType != typeof(object))
                        || conversion.ChildIndex is not int conversionChild)
                    {
                        booleanIndex = -1;
                        break;
                    }
                    booleanIndex = conversionChild;
                }
                if (booleanIndex >= 0 && booleanOps[booleanIndex].NodeType == ExpressionType.Constant
                    && booleanOps[booleanIndex].Operand is { Kind: IrOperandKind.Literal, LiteralValue: bool booleanValue })
                {
                    cursor = end;
                    if (emit)
                        visitor.TryEmitValue(typeof(bool), booleanValue);
                    return true;
                }
            }
        }
        if (comparison && TryCompileNaturalLiteral(visitor, program, ref cursor, operand, emit))
            return true;
        if (comparison && TryCompileAliasedIntegral(visitor, analysis, program, ref cursor, operand, emit))
            return true;
        return Compile(visitor, analysis, program, ref cursor, operand, predicate, emit);
    }

    private static bool TryCompileAliasedIntegral(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken operand, bool emit,
        bool admitNullable = false)
    {
        if (visitor.ColumnsProvider.HasAliases && !visitor.DontNeedAlias
            && visitor.ConverterContext is null && operand.Kind == RawShapeTokenKind.Node
            && (ExpressionType)operand.Bits == ExpressionType.MemberAccess
            && operand.Payload is Type type
            && (type == typeof(int) || type == typeof(long)
                || (admitNullable && (type == typeof(int?) || type == typeof(long?)))))
        {
            var end = cursor;
            if (IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, operand, out var decoded)
                && decoded[0].Operand is { Kind: IrOperandKind.Column } column
                && (column.ProjectionSlot is not null || column.AliasOrdinal >= 0)
                && TryRenderDecodedString(visitor, decoded, decoded[0], false, out var sql, type))
            {
                cursor = end;
                if (emit)
                    visitor.Builder!.Append(sql);
                return true;
            }
        }
        return false;
    }

    // Mirrors PredicateTranslator.NaturalComparisonLiteral on typed operands: an integral literal
    // lifted through Convert(Convert(n, double/float), Nullable<double/float>) renders as the bare
    // literal, because SQL promotes it to the floating operand type itself.
    private static bool TryCompileNaturalLiteral(BaseExpressionVisitor visitor, PackedShapeTokens program,
        ref PackedShapeTokens.Cursor cursor, RawShapeToken operand, bool emit)
    {
        var saved = cursor;

        if (operand.Kind != RawShapeTokenKind.Node
            || (ExpressionType)operand.Bits is not (ExpressionType.Convert or ExpressionType.ConvertChecked)
            || operand.Payload is not Type outerTarget
            || Nullable.GetUnderlyingType(outerTarget) is not { } floating
            || floating != typeof(double) && floating != typeof(float))
            return false;

        if (!IrOperationDecoder.TryReadOperatorHeader(program, ref cursor, out var outerHeader)
            || outerHeader.Method is not null || outerHeader.HasConversion)
            goto Reject;

        var inner = cursor.Next(program);
        if (inner.Kind != RawShapeTokenKind.Node
            || (ExpressionType)inner.Bits is not (ExpressionType.Convert or ExpressionType.ConvertChecked)
            || inner.Payload is not Type innerTarget || innerTarget != floating)
            goto Reject;

        if (!IrOperationDecoder.TryReadOperatorHeader(program, ref cursor, out var innerHeader)
            || innerHeader.Method is not null || innerHeader.HasConversion)
            goto Reject;

        var constant = cursor.Next(program);
        if (constant.Kind != RawShapeTokenKind.Node
            || (ExpressionType)constant.Bits != ExpressionType.Constant
            || constant.Payload is not Type literalType
            || literalType != typeof(byte) && literalType != typeof(sbyte)
                && literalType != typeof(short) && literalType != typeof(ushort)
                && literalType != typeof(int) && literalType != typeof(uint)
                && literalType != typeof(long) && literalType != typeof(ulong))
            goto Reject;

        var literal = cursor.Next(program);
        if (literal.Kind != RawShapeTokenKind.Constant || literal.Payload is null)
            goto Reject;

        var value = Convert.ToDecimal(literal.Payload);
        var exact = floating == typeof(double)
            ? (decimal)(double)value == value
            : (decimal)(float)value == value;
        if (!exact)
            goto Reject;

        if (emit)
            visitor.TryEmitValue(literalType, literal.Payload);
        return true;

    Reject:
        cursor = saved;
        return false;
    }

    private static bool TryCompileOuterMarker(BaseExpressionVisitor visitor, QueryAnalysis analysis,
        PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool emit)
    {
        var end = cursor;
        if (!IrOperationDecoder.TryDecodeOperand(program, ref end, analysis.Captures, node, out var operations)
            || !TryReadOuterMarkerIndex(operations, out var index)
            || !MemberTranslator.TryRenderOuterMarkerColumn(visitor, index, out var sql, out var columnName))
            return false;
        cursor = end;
        if (emit)
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(sql);
            if (columnName is not null)
                visitor.ColumnName = columnName;
            QueryIrDiagnostics.OnDecodedSqlOuterMarkerEmitted(analysis.CommandRef, analysis);
        }
        return true;
    }

    private static bool TryReadOuterMarkerIndex(IrOperation[] operations, out int index)
    {
        index = -1;
        if (operations.Length is not (3 or 4))
            return false;
        var root = operations[0];
        var memberIndex = 0;
        if (root.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
        {
            if (operations.Length != 4 || root.OperatorMethod is not null || root.HasConversion
                || root.ChildIndex != 1)
                return false;
            memberIndex = 1;
            root = operations[memberIndex];
        }
        else if (operations.Length != 3)
            return false;
        if (root.NodeType != ExpressionType.MemberAccess
            || root.Symbol is not PropertyInfo { DeclaringType: var declaringType, Name: nameof(OuterRefMarker.Ref) }
            || declaringType != typeof(OuterRefMarker)
            || root.ChildIndex != memberIndex + 1)
            return false;
        var marker = operations[memberIndex + 1];
        if (marker.NodeType != ExpressionType.New
            || marker.Symbol is not ConstructorInfo { DeclaringType: var markerType }
            || markerType != typeof(OuterRefMarker)
            || marker.ConstructorOperands is not [var literalIndex]
            || literalIndex != memberIndex + 2
            || operations[literalIndex].NodeType != ExpressionType.Constant
            || operations[literalIndex].Operand is not { Kind: IrOperandKind.Literal, LiteralValue: int slot })
            return false;
        index = slot;
        return true;
    }

    private static bool CompileConvert(BaseExpressionVisitor visitor, QueryAnalysis analysis, PackedShapeTokens program,
        ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool predicate, bool emit)
    {
        if (!IrOperationDecoder.TryReadOperatorHeader(program, ref cursor, out var header)
            || header.HasConversion || !IsAdmittedNumericConversionMethod(header.Method)
            || node.Payload is not Type targetType)
            return false;

        var operand = cursor.Next(program);
        if (operand.Kind != RawShapeTokenKind.Node || operand.Payload is not Type sourceType)
            return false;

        var end = cursor;
        if (sourceType == typeof(object) && targetType == typeof(string) && !predicate
            && (ExpressionType)operand.Bits == ExpressionType.Call
            && TryCompileDynamicValue(visitor, analysis, program, ref end, operand, emit))
        {
            cursor = end;
            return true;
        }

        var cast = TypeFacts.TryGetNumericConversion(sourceType, targetType, out var underlying);
        if (!cast)
        {
            var sameUnderlying = (Nullable.GetUnderlyingType(sourceType) ?? sourceType)
                == (Nullable.GetUnderlyingType(targetType) ?? targetType);
            // The public ordering selectors return object. Built-in boxing does not add SQL syntax.
            var boxing = targetType == typeof(object) && !predicate;
            if (!sameUnderlying && !boxing)
                return false;
        }

        if (cast && emit)
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(visitor.Kw("cast("));
        }

        if (!Compile(visitor, analysis, program, ref cursor, operand, predicate: false, emit))
            return false;

        if (cast && emit)
            visitor.Builder!.Append(visitor.Kw(" as ")).Append(visitor.Dialect.MakeTypeName(underlying)).Append(')');
        return true;
    }

    private static bool IsAdmittedNumericConversionMethod(MethodInfo? method)
        => method is null
            || method.DeclaringType == typeof(decimal)
                && method.IsSpecialName
                && method.Name is "op_Implicit" or "op_Explicit" or "op_CheckedExplicit";

    private static bool IsAdmittedUnaryArithmeticMethod(MethodInfo? method)
        => method is null
            || method.DeclaringType == typeof(decimal)
                && method.IsSpecialName
                && method.Name is "op_UnaryNegation" or "op_UnaryPlus" or "op_CheckedUnaryNegation";

    private static bool CompileUnaryOperator(BaseExpressionVisitor visitor, QueryAnalysis analysis, PackedShapeTokens program,
        ref PackedShapeTokens.Cursor cursor, string sqlOperator, bool emit)
    {
        if (!IrOperationDecoder.TryReadOperatorHeader(program, ref cursor, out var header)
            || header.HasConversion || !IsAdmittedUnaryArithmeticMethod(header.Method))
            return false;

        var operand = cursor.Next(program);
        if (operand.Kind != RawShapeTokenKind.Node)
            return false;

        if (emit)
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(sqlOperator).Append('(');
        }

        if (!Compile(visitor, analysis, program, ref cursor, operand, predicate: false, emit))
            return false;

        if (emit)
            visitor.Builder!.Append(')');
        return true;
    }

    private static bool ReadOperand(BaseExpressionVisitor visitor, PackedShapeTokens program,
        ref PackedShapeTokens.Cursor cursor, RawShapeToken node, out Operand operand, bool allowBoolean = false, QueryAnalysis? analysis = null)
    {
        operand = default;
        if (node.Kind != RawShapeTokenKind.Node || node.Payload is not Type type)
            return false;

        // Lifted operands keep their nullable result type in the node token; the underlying
        // numeric (or string/decimal) shape is what the SQL emission below consumes.
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (!(underlying == typeof(int) || underlying == typeof(long) || underlying == typeof(short)
                || underlying == typeof(byte) || underlying == typeof(double) || underlying == typeof(float)
                 || underlying == typeof(decimal) || underlying == typeof(DateTime)
                 || underlying == typeof(DateTimeOffset) || type == typeof(string)
                 || (allowBoolean && underlying == typeof(bool))))
            return false;

        switch ((ExpressionType)node.Bits)
        {
            case ExpressionType.Parameter:
                if (cursor.Next(program).Kind != RawShapeTokenKind.Parameter || type != visitor.EntityType
                    || visitor.ColumnsProvider.FindQueryCommand(type, visitor.IncludeNestedSources).Item2?.SelectList
                        is not [{ PropertyType: var propertyType } scalar] || propertyType != type
                    || string.IsNullOrEmpty(scalar.PropertyName ?? scalar.OutputName))
                    return false;
                operand = new Operand(type, null, null, null, -2);
                return true;
            case ExpressionType.Constant:
                var literal = cursor.Next(program);
                if (literal.Kind != RawShapeTokenKind.Constant)
                    return false;
                // TryEmitValue renders nullable constants only when null (or bool?); a non-null
                // nullable literal keeps the legacy fallback instead of emitting nothing.
                if (literal.Payload is not null && Nullable.GetUnderlyingType(type) is not null
                    && type != typeof(bool?))
                    return false;
                operand = new Operand(type, literal.Payload, null, null, -1);
                return true;
            case ExpressionType.Call:
                if (cursor.Next(program) is not { Kind: RawShapeTokenKind.Symbol, Payload: MethodInfo method }
                    || method.DeclaringType != typeof(SqlFunctions) || method.Name != nameof(SqlFunctions.Parameter)
                    || cursor.Next(program).Kind != RawShapeTokenKind.Null
                    || cursor.Next(program) is not { Kind: RawShapeTokenKind.Count, Bits: 1 }
                    || cursor.Next(program) is not { Kind: RawShapeTokenKind.Node, Bits: (int)ExpressionType.Constant, Payload: Type indexType }
                    || indexType != typeof(int)
                    || cursor.Next(program) is not { Kind: RawShapeTokenKind.Constant, Payload: int index } || index < 0)
                    return false;
                operand = new Operand(type, null, null, null, -1, index);
                return true;
            case ExpressionType.MemberAccess:
                var symbol = cursor.Next(program);
                var owner = cursor.Next(program);
                if (owner.Kind == RawShapeTokenKind.Node && owner.Bits == (int)ExpressionType.MemberAccess)
                {
                    // A chain of captured fields or properties is one slot. Do not consume
                    // provider-translated members such as string.Length or DateTime.Year.
                    while (owner.Kind == RawShapeTokenKind.Node && owner.Bits == (int)ExpressionType.MemberAccess)
                    {
                        if (owner.Payload is not Type receiver || receiver.IsValueType || receiver == typeof(string)
                            || receiver.IsArray || receiver.IsAssignableTo(typeof(System.Collections.IEnumerable)))
                            return false;
                        if (cursor.Next(program).Kind != RawShapeTokenKind.Symbol)
                            return false;
                        owner = cursor.Next(program);
                    }
                }
                if (owner.Kind == RawShapeTokenKind.OwnerType && symbol.Payload is FieldInfo or PropertyInfo)
                {
                    operand = new Operand(type, null, null, null, cursor.Slot++);
                    return true;
                }
                if (owner.Kind != RawShapeTokenKind.Node || owner.Bits != (int)ExpressionType.Parameter
                    || owner.Payload is not Type sourceType || sourceType != visitor.EntityType || symbol.Payload is not PropertyInfo property
                     || visitor.ColumnsProvider.HasAliases && !visitor.DontNeedAlias && visitor is not ConditionalTestVisitor
                    || visitor.ColumnsProvider.FindQueryCommand(visitor.EntityType, visitor.IncludeNestedSources).Item2 is not null
                    || visitor.EntityType.IsAssignableTo(typeof(IProjection))
                    || MemberTranslator.ResolveConverter(visitor, property) is not null)
                    return false;
                if (cursor.Next(program).Kind != RawShapeTokenKind.Parameter)
                    return false;
                var column = MemberTranslator.ResolveRangeColumnsMember(visitor, property)
                    ?? property.GetPropertyColumnName(visitor.Options, visitor.EntityType);
                if (string.IsNullOrEmpty(column))
                    return false;
                 string? alias = null;
                 if (visitor is ConditionalTestVisitor && visitor.ColumnsProvider.HasAliases && !visitor.DontNeedAlias)
                 {
                     if (((analysis?.CommandRef.Joins ?? visitor.ColumnsProvider.FindInScopeQueryCommand(visitor.EntityType)?.Command?.Joins) is { Length: > 0 })
                         || (alias = visitor.AliasProvider?.FindAlias(visitor.Dim)) is null)
                         return false;
                 }
                 operand = new Operand(type, null, column,
                     MemberTranslator.ResolveCollation(visitor, visitor.EntityType, property), -1, Alias: alias);
                return true;
            default:
                return false;
        }
    }

    private readonly record struct Operand(Type Type, object? Literal, string? Column, string? Collation, int Slot, int Position = -1, string? Alias = null)
    {
        internal void Emit(BaseExpressionVisitor visitor, QueryAnalysis analysis, CapturedValueCache? capturedValues = null)
        {
            if (Position >= 0)
                NormSqlTranslator.EmitPositionalParameter(visitor, Position);
            else if (Column is not null)
                EmitColumn(visitor);
            else if (Slot == -2)
            {
                if (!MemberTranslator.TryEmitScalarSource(visitor, Type))
                    throw new InvalidOperationException("The scalar source is no longer available.");
            }
            else if (Slot >= 0)
            {
                // The slot identity for parameter registration comes from the preparation
                // result descriptor when present (issue #542), so emission does not read
                // analysis.SlotSources; the value itself is read by descriptor path.
                var source = analysis.Result is { } result && (uint)Slot < (uint)result.Slots.Length
                    ? result.BuildSlotSourceExpression(Slot, Slot < analysis.Handles.Length ? analysis.Handles[Slot] : null)
                        ?? analysis.SlotSources[Slot]
                    : analysis.SlotSources[Slot];
                var name = visitor.Options.ParameterNamePrefix + analysis.Captures[Slot].Name;
                var values = capturedValues ?? CapturedValueCache.Current ?? new CapturedValueCache(analysis);
                visitor.EmitParameter(visitor.TryAddCapturedParameter(name, values.ReadSlot(analysis, Slot, visitor.QueryProvider), source));
            }
            else
                visitor.TryEmitValue(Type, Literal);
        }

        internal void EmitColumn(BaseExpressionVisitor visitor)
        {
            if (Alias is not null)
                visitor.Builder!.Append(Alias).Append('.');
            MemberTranslator.AppendColumn(visitor, Column!, Collation);
            visitor.ColumnName = Column;
        }
    }
}
