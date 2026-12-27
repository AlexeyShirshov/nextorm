using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Rewrites the <see cref="CommonFunctions"/> scalar functions that have a native in-memory equivalent
/// before the in-memory provider compiles an expression. It replaces each call with the matching
/// <see cref="InMemoryScalarFunctions"/> helper (and <c>collate</c> with its argument, since the
/// in-memory provider's comparisons are already ordinal). Without this the compiled expression would
/// evaluate the <c>SqlFunctions.Sql</c> marker (which is <c>null</c>) and fail with a
/// <see cref="NullReferenceException"/>.
/// </summary>
internal sealed class InMemoryScalarFunctionRewriter : ExpressionVisitor
{
    private static readonly ConcurrentDictionary<MethodInfo, ParameterInfo[]> ParameterCache = new();

    private static ParameterInfo[] Parameters(MethodInfo method) =>
        ParameterCache.GetOrAdd(method, static m => m.GetParameters());

    private static readonly Dictionary<string, MethodInfo> Helpers = new(StringComparer.Ordinal)
    {
        [nameof(CommonFunctions.left)] = Helper(nameof(InMemoryScalarFunctions.Left)),
        [nameof(CommonFunctions.right)] = Helper(nameof(InMemoryScalarFunctions.Right)),
        [nameof(CommonFunctions.lpad)] = Helper(nameof(InMemoryScalarFunctions.Lpad)),
        [nameof(CommonFunctions.rpad)] = Helper(nameof(InMemoryScalarFunctions.Rpad)),
        [nameof(CommonFunctions.repeat)] = Helper(nameof(InMemoryScalarFunctions.Repeat)),
        [nameof(CommonFunctions.reverse)] = Helper(nameof(InMemoryScalarFunctions.Reverse)),
        [nameof(CommonFunctions.space)] = Helper(nameof(InMemoryScalarFunctions.Space)),
        [nameof(CommonFunctions.concat_ws)] = Helper(nameof(InMemoryScalarFunctions.ConcatWs)),
        [nameof(CommonFunctions.translate)] = Helper(nameof(InMemoryScalarFunctions.Translate)),
        [nameof(CommonFunctions.ascii)] = Helper(nameof(InMemoryScalarFunctions.Ascii)),
        [nameof(CommonFunctions.@char)] = Helper(nameof(InMemoryScalarFunctions.Char)),
        [nameof(CommonFunctions.bit_length)] = Helper(nameof(InMemoryScalarFunctions.BitLength)),
        [nameof(CommonFunctions.octet_length)] = Helper(nameof(InMemoryScalarFunctions.OctetLength)),
        [nameof(CommonFunctions.cot)] = Helper(nameof(InMemoryScalarFunctions.Cot)),
        [nameof(CommonFunctions.degrees)] = Helper(nameof(InMemoryScalarFunctions.Degrees)),
        [nameof(CommonFunctions.radians)] = Helper(nameof(InMemoryScalarFunctions.Radians)),
        [nameof(CommonFunctions.pi)] = Helper(nameof(InMemoryScalarFunctions.Pi)),
        [nameof(CommonFunctions.is_distinct_from)] = Helper(nameof(InMemoryScalarFunctions.IsDistinctFrom)),
        [nameof(CommonFunctions.is_not_distinct_from)] = Helper(nameof(InMemoryScalarFunctions.IsNotDistinctFrom))
    };

    private static readonly Dictionary<string, MethodInfo> SqliteHelpers = new(StringComparer.Ordinal)
    {
        ["hex"] = Helper(nameof(InMemoryScalarFunctions.Hex)),
        ["unhex"] = Helper(nameof(InMemoryScalarFunctions.Unhex)),
        ["octet_length"] = Helper(nameof(InMemoryScalarFunctions.OctetLength)),
        ["unicode"] = Helper(nameof(InMemoryScalarFunctions.Unicode)),
        ["char"] = Helper(nameof(InMemoryScalarFunctions.CharFromCodes)),
        ["typeof"] = Helper(nameof(InMemoryScalarFunctions.TypeOf)),
        ["acos"] = Helper(nameof(InMemoryScalarFunctions.Acos)),
        ["acosh"] = Helper(nameof(InMemoryScalarFunctions.Acosh)),
        ["asin"] = Helper(nameof(InMemoryScalarFunctions.Asin)),
        ["asinh"] = Helper(nameof(InMemoryScalarFunctions.Asinh)),
        ["atan"] = Helper(nameof(InMemoryScalarFunctions.Atan)),
        ["atan2"] = Helper(nameof(InMemoryScalarFunctions.Atan2)),
        ["atanh"] = Helper(nameof(InMemoryScalarFunctions.Atanh)),
        ["cosh"] = Helper(nameof(InMemoryScalarFunctions.Cosh)),
        ["log10"] = Helper(nameof(InMemoryScalarFunctions.Log10)),
        ["log2"] = Helper(nameof(InMemoryScalarFunctions.Log2)),
        ["mod"] = Helper(nameof(InMemoryScalarFunctions.Mod)),
        ["sinh"] = Helper(nameof(InMemoryScalarFunctions.Sinh)),
        ["tanh"] = Helper(nameof(InMemoryScalarFunctions.Tanh))
    };

    private static readonly Dictionary<string, MethodInfo> PostgresRangeHelpers = new(StringComparer.Ordinal)
    {
        [nameof(PostgresFunctions.overlaps)] = Helper(nameof(InMemoryScalarFunctions.RangeOverlaps)),
        [nameof(PostgresFunctions.range_contained_by)] = Helper(nameof(InMemoryScalarFunctions.RangeContainedBy)),
        [nameof(PostgresFunctions.isempty)] = Helper(nameof(InMemoryScalarFunctions.RangeIsEmpty)),
        [nameof(PostgresFunctions.lower)] = Helper(nameof(InMemoryScalarFunctions.RangeLower)),
        [nameof(PostgresFunctions.upper)] = Helper(nameof(InMemoryScalarFunctions.RangeUpper)),
        [nameof(PostgresFunctions.lower_inc)] = Helper(nameof(InMemoryScalarFunctions.RangeLowerInc)),
        [nameof(PostgresFunctions.upper_inc)] = Helper(nameof(InMemoryScalarFunctions.RangeUpperInc)),
        [nameof(PostgresFunctions.lower_inf)] = Helper(nameof(InMemoryScalarFunctions.RangeLowerInf)),
        [nameof(PostgresFunctions.upper_inf)] = Helper(nameof(InMemoryScalarFunctions.RangeUpperInf)),
        [nameof(PostgresFunctions.range_union)] = Helper(nameof(InMemoryScalarFunctions.RangeUnion)),
        [nameof(PostgresFunctions.range_intersection)] = Helper(nameof(InMemoryScalarFunctions.RangeIntersection)),
        [nameof(PostgresFunctions.range_difference)] = Helper(nameof(InMemoryScalarFunctions.RangeDifference)),
        [nameof(PostgresFunctions.range_adjacent)] = Helper(nameof(InMemoryScalarFunctions.RangeAdjacent)),
        [nameof(PostgresFunctions.range_strictly_left_of)] = Helper(nameof(InMemoryScalarFunctions.RangeStrictlyLeftOf)),
        [nameof(PostgresFunctions.range_strictly_right_of)] = Helper(nameof(InMemoryScalarFunctions.RangeStrictlyRightOf)),
        [nameof(PostgresFunctions.range_not_extend_right_of)] = Helper(nameof(InMemoryScalarFunctions.RangeNotExtendRightOf)),
        [nameof(PostgresFunctions.range_not_extend_left_of)] = Helper(nameof(InMemoryScalarFunctions.RangeNotExtendLeftOf)),
        [nameof(PostgresFunctions.empty_range)] = Helper(nameof(InMemoryScalarFunctions.RangeEmpty)),
        [nameof(PostgresFunctions.range_merge)] = Helper(nameof(InMemoryScalarFunctions.RangeMerge)),
        [nameof(PostgresFunctions.multirange)] = Helper(nameof(InMemoryScalarFunctions.RangeMultiFromRange))
    };

    private static readonly Dictionary<string, MethodInfo> MultiRangeHelpers = new(StringComparer.Ordinal)
    {
        ["overlaps:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiOverlaps)),
        ["overlaps:mr"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiOverlapsRange)),
        ["overlaps:rm"] = Helper(nameof(InMemoryScalarFunctions.RangeRangeOverlapsMulti)),
        ["range_contains:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiContainsMulti)),
        ["range_contains:mr"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiContainsRange)),
        ["range_contains:rm"] = Helper(nameof(InMemoryScalarFunctions.RangeRangeContainsMulti)),
        ["range_contains:mv"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiContainsValue)),
        ["range_contained_by:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiContainedByMulti)),
        ["range_contained_by:mr"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiContainedByRange)),
        ["range_contained_by:rm"] = Helper(nameof(InMemoryScalarFunctions.RangeContainedByMulti)),
        ["range_union:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiUnion)),
        ["range_intersection:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiIntersection)),
        ["range_difference:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiDifference)),
        ["range_strictly_left_of:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiStrictlyLeftOf)),
        ["range_strictly_right_of:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiStrictlyRightOf)),
        ["range_not_extend_right_of:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiNotExtendRightOf)),
        ["range_not_extend_left_of:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiNotExtendLeftOf)),
        ["range_adjacent:mm"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiAdjacent)),
        ["range_merge:m"] = Helper(nameof(InMemoryScalarFunctions.RangeMergeMulti)),
        ["isempty:m"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiIsEmpty)),
        ["lower:m"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiLower)),
        ["upper:m"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiUpper)),
        ["lower_inc:m"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiLowerInc)),
        ["upper_inc:m"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiUpperInc)),
        ["lower_inf:m"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiLowerInf)),
        ["upper_inf:m"] = Helper(nameof(InMemoryScalarFunctions.RangeMultiUpperInf))
    };

    // The SQLite FTS3/FTS4/FTS5 members are SQL-only. Their marker bodies throw, but the in-memory
    // provider compiles the call against the null SqlFunctions.Sqlite surface, so the callvirt
    // faults with NullReferenceException before the body runs; reject them explicitly instead.
    private static readonly HashSet<string> SqliteFtsFunctionNames = new(StringComparer.Ordinal)
    {
        nameof(SqliteFunctions.Match),
        nameof(SqliteFunctions.MatchTable),
        nameof(SqliteFunctions.FTS5bm25),
        nameof(SqliteFunctions.Highlight),
        nameof(SqliteFunctions.Snippet),
        nameof(SqliteFunctions.Rank),
        nameof(SqliteFunctions.RowId),
        nameof(SqliteFunctions.FTS3Offsets),
        nameof(SqliteFunctions.FTS3MatchInfo),
        nameof(SqliteFunctions.FTS3Snippet)
    };

    private static readonly HashSet<string> RangeConstructors = new(StringComparer.Ordinal)
    {
        nameof(PostgresFunctions.int4range), nameof(PostgresFunctions.int8range),
        nameof(PostgresFunctions.numrange), nameof(PostgresFunctions.tsrange),
        nameof(PostgresFunctions.tstzrange), nameof(PostgresFunctions.daterange)
    };

    /// <summary>
    /// The portable binary functions <c>base64_encode</c>/<c>base64_decode</c>/<c>crypt_gen_random</c>
    /// are SQL-only. Rejecting them explicitly keeps the failure a <see cref="NotSupportedException"/>
    /// instead of compiling the marker call on the null <see cref="SqlFunctions.Sql"/> surface.
    /// </summary>
    private static readonly HashSet<string> PortableBinaryFunctionNames = new(StringComparer.Ordinal)
    {
        nameof(CommonFunctions.base64_encode), nameof(CommonFunctions.base64_decode),
        nameof(CommonFunctions.crypt_gen_random)
    };

    /// <summary>
    /// The legacy session-info family and the UUID generators declared on
    /// <see cref="CommonFunctions"/> (#559 B-04 round 4, ESCALATE disposition). They are
    /// deliberately absent from <c>SessionInfoFunctionTranslator.IsIdentityFunction</c>
    /// (identity = the later server/connection family) and from the UUID SQL translator's
    /// in-memory surface, so the resolver must refuse them by declaring type + signature —
    /// never by method name alone (a user method named <c>version</c> stays a CLR call).
    /// The marker bodies return <c>default!</c>: invoking them faults on the null
    /// <c>SqlFunctions.Sql</c> receiver or silently materializes the default through a
    /// non-null receiver (<c>SqlFunctions.Postgres</c>), so neither outcome is a contract.
    /// </summary>
    private static readonly HashSet<string> LegacySessionAndUuidFunctionNames = new(StringComparer.Ordinal)
    {
        nameof(CommonFunctions.current_user), nameof(CommonFunctions.session_user),
        nameof(CommonFunctions.current_schema), nameof(CommonFunctions.current_database),
        nameof(CommonFunctions.version), nameof(CommonFunctions.gen_random_uuid),
        nameof(CommonFunctions.uuidv7)
    };

    /// <summary>
    /// The PostgreSQL-only scalar members of the string, numeric, date/time, UUID and binary-string
    /// families (and the PostgreSQL numeric-scale members <c>scale</c>/<c>min_scale</c>/<c>trim_scale</c>)
    /// are SQL-only. Rejecting them explicitly keeps the failure a <see cref="NotSupportedException"/>
    /// instead of a compiled call on the null <see cref="SqlFunctions.Postgres"/> marker surface. The
    /// refusals (<c>casefold</c>, <c>gamma</c>/<c>tgamma</c>/<c>lgamma</c>, <c>pg_sleep*</c>,
    /// <c>crc32</c>/<c>crc32c</c>) are listed for the same reason: their member bodies throw, but the
    /// call is compiled against the null surface first.
    /// </summary>
    private static readonly HashSet<string> PostgresSqlOnlyScalarFunctionNames = new(StringComparer.Ordinal)
    {
        nameof(PostgresFunctions.scale), nameof(PostgresFunctions.min_scale), nameof(PostgresFunctions.trim_scale),
        nameof(PostgresFunctions.btrim), nameof(PostgresFunctions.ltrim), nameof(PostgresFunctions.rtrim),
        nameof(PostgresFunctions.starts_with), nameof(PostgresFunctions.parse_ident),
        nameof(PostgresFunctions.quote_ident), nameof(PostgresFunctions.quote_literal),
        nameof(PostgresFunctions.quote_nullable), nameof(PostgresFunctions.to_ascii),
        nameof(PostgresFunctions.to_hex), nameof(PostgresFunctions.to_oct), nameof(PostgresFunctions.to_bin),
        nameof(PostgresFunctions.convert_from), nameof(PostgresFunctions.convert_to),
        nameof(PostgresFunctions.encode), nameof(PostgresFunctions.decode),
        nameof(PostgresFunctions.normalize), nameof(PostgresFunctions.unistr),
        nameof(PostgresFunctions.regexp_match),
        nameof(PostgresFunctions.json), nameof(PostgresFunctions.json_scalar),
        nameof(PostgresFunctions.json_serialize), nameof(PostgresFunctions.json_extract_path),
        nameof(PostgresFunctions.json_extract_path_text), nameof(PostgresFunctions.jsonb_extract_path),
        nameof(PostgresFunctions.jsonb_extract_path_text), nameof(PostgresFunctions.jsonb_set_lax),
        nameof(PostgresFunctions.jsonb_path_exists_tz), nameof(PostgresFunctions.jsonb_path_match_tz),
        nameof(PostgresFunctions.jsonb_path_query_array_tz), nameof(PostgresFunctions.jsonb_path_query_first_tz),
        nameof(PostgresFunctions.jsonb_populate_record_valid),
        nameof(PostgresFunctions.div), nameof(PostgresFunctions.erf), nameof(PostgresFunctions.erfc),
        nameof(PostgresFunctions.random_normal),
        nameof(PostgresFunctions.acosd), nameof(PostgresFunctions.asind), nameof(PostgresFunctions.atand),
        nameof(PostgresFunctions.atan2d), nameof(PostgresFunctions.cosd), nameof(PostgresFunctions.cotd),
        nameof(PostgresFunctions.sind), nameof(PostgresFunctions.tand),
        nameof(PostgresFunctions.casefold), nameof(PostgresFunctions.gamma),
        nameof(PostgresFunctions.tgamma), nameof(PostgresFunctions.lgamma),
        nameof(PostgresFunctions.date_subtract), nameof(PostgresFunctions.justify_interval),
        nameof(PostgresFunctions.make_timestamptz), nameof(PostgresFunctions.clock_timestamp),
        nameof(PostgresFunctions.statement_timestamp), nameof(PostgresFunctions.transaction_timestamp),
        nameof(PostgresFunctions.timeofday), nameof(PostgresFunctions.isfinite),
        nameof(PostgresFunctions.pg_sleep), nameof(PostgresFunctions.pg_sleep_for),
        nameof(PostgresFunctions.pg_sleep_until),
        nameof(PostgresFunctions.uuid_extract_timestamp), nameof(PostgresFunctions.uuid_extract_version),
        nameof(PostgresFunctions.get_bit), nameof(PostgresFunctions.set_bit),
        nameof(PostgresFunctions.get_byte), nameof(PostgresFunctions.set_byte),
        nameof(PostgresFunctions.bit_count), nameof(PostgresFunctions.crc32), nameof(PostgresFunctions.crc32c),
        nameof(PostgresFunctions.trim_array),
        nameof(PostgresFunctions.current_schemas), nameof(PostgresFunctions.current_role),
        nameof(PostgresFunctions.current_catalog),
        nameof(PostgresFunctions.pg_postmaster_start_time),
        nameof(PostgresFunctions.pg_current_logfile), nameof(PostgresFunctions.pg_conf_load_time),
        nameof(PostgresFunctions.pg_jit_available), nameof(PostgresFunctions.pg_my_temp_schema),
        nameof(PostgresFunctions.pg_is_other_temp_schema),
        nameof(PostgresFunctions.pg_notification_queue_usage),
        nameof(PostgresFunctions.pg_blocking_pids),
        nameof(PostgresFunctions.pg_safe_snapshot_blocking_pids),
        nameof(PostgresFunctions.pg_trigger_depth),
        nameof(PostgresFunctions.pg_collation_is_visible), nameof(PostgresFunctions.pg_conversion_is_visible),
        nameof(PostgresFunctions.pg_function_is_visible), nameof(PostgresFunctions.pg_opclass_is_visible),
        nameof(PostgresFunctions.pg_operator_is_visible), nameof(PostgresFunctions.pg_opfamily_is_visible),
        nameof(PostgresFunctions.pg_statistics_obj_is_visible), nameof(PostgresFunctions.pg_table_is_visible),
        nameof(PostgresFunctions.pg_ts_config_is_visible), nameof(PostgresFunctions.pg_ts_dict_is_visible),
        nameof(PostgresFunctions.pg_ts_parser_is_visible), nameof(PostgresFunctions.pg_ts_template_is_visible),
        nameof(PostgresFunctions.pg_type_is_visible), nameof(PostgresFunctions.pg_char_to_encoding),
        nameof(PostgresFunctions.pg_encoding_to_char), nameof(PostgresFunctions.pg_basetype),
        nameof(PostgresFunctions.pg_describe_object), nameof(PostgresFunctions.pg_tablespace_location),
        nameof(PostgresFunctions.pg_settings_get_flags), nameof(PostgresFunctions.pg_index_has_property),
        nameof(PostgresFunctions.pg_indexam_has_property),
        nameof(PostgresFunctions.pg_index_column_has_property), nameof(PostgresFunctions.pg_input_is_valid),
        nameof(PostgresFunctions.pg_get_serial_sequence),
        nameof(PostgresFunctions.pg_get_function_arguments),
        nameof(PostgresFunctions.pg_get_function_identity_arguments),
        nameof(PostgresFunctions.pg_get_function_result), nameof(PostgresFunctions.pg_get_functiondef),
        nameof(PostgresFunctions.pg_get_indexdef), nameof(PostgresFunctions.pg_get_partition_constraintdef),
        nameof(PostgresFunctions.pg_get_partkeydef), nameof(PostgresFunctions.pg_get_ruledef),
        nameof(PostgresFunctions.pg_get_statisticsobjdef), nameof(PostgresFunctions.pg_get_triggerdef),
        nameof(PostgresFunctions.pg_get_userbyid), nameof(PostgresFunctions.pg_get_viewdef),
        nameof(PostgresFunctions.pg_get_expr), nameof(PostgresFunctions.pg_get_constraintdef),
        nameof(PostgresFunctions.pg_has_role), nameof(PostgresFunctions.pg_current_snapshot),
        nameof(PostgresFunctions.pg_current_xact_id),
        nameof(PostgresFunctions.pg_current_xact_id_if_assigned),
        nameof(PostgresFunctions.pg_snapshot_xmax), nameof(PostgresFunctions.pg_snapshot_xmin),
        nameof(PostgresFunctions.pg_visible_in_snapshot),
        nameof(PostgresFunctions.pg_xact_commit_timestamp), nameof(PostgresFunctions.pg_xact_status),
        nameof(PostgresFunctions.array_to_tsvector), nameof(PostgresFunctions.json_to_tsvector),
        nameof(PostgresFunctions.jsonb_to_tsvector), nameof(PostgresFunctions.get_current_ts_config),
        nameof(PostgresFunctions.numnode), nameof(PostgresFunctions.querytree),
        nameof(PostgresFunctions.setweight), nameof(PostgresFunctions.strip),
        nameof(PostgresFunctions.ts_delete), nameof(PostgresFunctions.ts_filter),
        nameof(PostgresFunctions.ts_rewrite), nameof(PostgresFunctions.tsquery_phrase),
        nameof(PostgresFunctions.tsvector_to_array), nameof(PostgresFunctions.ts_lexize),
        nameof(PostgresFunctions.any_value), nameof(PostgresFunctions.regr_sxx),
        nameof(PostgresFunctions.regr_sxy), nameof(PostgresFunctions.regr_syy),
        nameof(PostgresFunctions.xmlagg), nameof(PostgresFunctions.json_agg_strict),
        nameof(PostgresFunctions.jsonb_agg_strict),
        nameof(PostgresFunctions.json_object_agg_unique),
        nameof(PostgresFunctions.json_object_agg_unique_strict),
        nameof(PostgresFunctions.json_arrayagg), nameof(PostgresFunctions.jsonb_arrayagg),
        nameof(PostgresFunctions.json_objectagg), nameof(PostgresFunctions.json_objectagg_unique),
        nameof(PostgresFunctions.jsonb_objectagg), nameof(PostgresFunctions.grouping)
    };

    internal static Expression Rewrite(Expression expression) => new InMemoryScalarFunctionRewriter().Visit(expression)!;

    /// <summary>
    /// Resolves the in-memory scalar helper for a source function call (issue #551): the same
    /// dispatch <see cref="VisitMethodCall"/> applies, minus expression rewriting. Returns the
    /// helper method to invoke, or <see langword="null"/> when the call passes through unmapped.
    /// Refusal sets throw <see cref="NotSupportedException"/> with the rewriter's messages, so the
    /// interpreter fails closed exactly where the compiled path did.
    /// </summary>
    internal static MethodInfo? ResolveScalarHelper(MethodInfo method)
    {
        var declaring = method.DeclaringType;
        if (declaring is not null && typeof(MySqlFunctions).IsAssignableFrom(declaring))
            throw new NotSupportedException(
                $"The {method.Name} function requires a MySQL/MariaDB provider and cannot be evaluated by the in-memory provider.");
        if (declaring == typeof(SqlServerFunctions))
            throw new NotSupportedException($"The {method.Name} function is not supported by the in-memory provider.");
        if (declaring == typeof(ClickHouseFunctions)
            && method.Name is "log2" or "cbrt" or "exp2" or "exp10")
            throw new NotSupportedException($"The {method.Name} function is not supported by the in-memory provider.");
        if (SessionInfoFunctionTranslator.IsIdentityFunction(declaring, method.Name))
            throw new NotSupportedException($"The {method.Name} function is not supported by the in-memory provider.");

        // SqlFunctions.Parameter<T>/Column<T> (#559 B-04 round 4): a literal Parameter index
        // never reaches this resolver (decoded as PositionalParameter, read by the standard
        // ReadPositional route in EvalCall before any SQL-family dispatch), so a Parameter
        // call observed here carries a non-constant index — the SQL translator refuses that
        // shape (NormSqlTranslator), and the in-memory provider refuses it explicitly too
        // instead of materializing default(T) from the marker body. Column<T> keeps its
        // contractual refusal message from the marker body.
        if (declaring == typeof(SqlFunctions))
        {
            if (method.Name == nameof(SqlFunctions.Column))
                throw new NotSupportedException(
                    "SqlFunctions.Column can only be used inside a query expression; the in-memory provider does not support column-by-name access.");
            if (method.Name == nameof(SqlFunctions.Parameter))
                throw new NotSupportedException(
                    $"The {method.Name} function is not supported by the in-memory provider with a non-constant positional index.");
            return null;
        }

        if (declaring == typeof(CommonFunctions))
        {
            if (LegacySessionAndUuidFunctionNames.Contains(method.Name)
                || PortableBinaryFunctionNames.Contains(method.Name))
                throw new NotSupportedException($"The {method.Name} function is not supported by the in-memory provider.");
            return Helpers.TryGetValue(method.Name, out var helper) ? helper : null;
        }
        if (declaring == typeof(SqliteFunctions))
        {
            if (SqliteFtsFunctionNames.Contains(method.Name))
                throw new NotSupportedException($"The {method.Name} function is not supported by the in-memory provider.");
            if (SqliteHelpers.TryGetValue(method.Name, out var sqliteHelper))
                return sqliteHelper;
            throw new NotSupportedException(
                $"The SQLite function '{method.Name}' is not supported by this provider.");
        }
        if (declaring == typeof(PostgresFunctions))
        {
            if (PostgresSqlOnlyScalarFunctionNames.Contains(method.Name))
                throw new NotSupportedException($"The {method.Name} function is not supported by the in-memory provider.");
            return PostgresRangeHelpers.TryGetValue(method.Name, out var rangeHelper) ? rangeHelper : null;
        }
        return null;
    }

    /// <summary>
    /// Range/multirange helper resolution shared by the legacy expression rewriter and the
    /// IR interpreter (#559 B-04): covers both the provider <see cref="PostgresFunctions"/>
    /// surface and the nested <c>SqlFunctions.Postgres</c> surface, with the same dispatch
    /// order as <see cref="VisitMethodCall"/> (multirange arrays, then range_contains
    /// overloads, then constructors, then the plain range helpers).
    /// </summary>
    internal static MethodInfo? TryResolveRangeHelper(MethodInfo method)
    {
        var declaring = method.DeclaringType;
        var isPostgres = declaring == typeof(PostgresFunctions)
            || (declaring?.DeclaringType == typeof(SqlFunctions) && declaring.Name == "Postgres");
        if (!isPostgres)
            return null;

        var parameters = Parameters(method);
        if (parameters.Any(p => RangeTypeFacts.IsRangeArray(p.ParameterType)))
        {
            var key = method.Name + ":" + MultiRangeShapeOf(parameters);
            return MultiRangeHelpers.TryGetValue(key, out var multiHelper) ? multiHelper : null;
        }

        if (method.Name == nameof(PostgresFunctions.range_contains))
        {
            var secondParameter = parameters.Length > 1 ? parameters[1].ParameterType : typeof(object);
            var isRange = RangeTypeFacts.IsRange(secondParameter);
            return Helper(isRange ? nameof(InMemoryScalarFunctions.RangeContainsRange) : nameof(InMemoryScalarFunctions.RangeContainsValue));
        }

        if (RangeConstructors.Contains(method.Name))
        {
            RangeTypeFacts.TryGetRangeBoundType(method.ReturnType, out var boundType);
            return Helper(nameof(InMemoryScalarFunctions.RangeCtor)).MakeGenericMethod(boundType);
        }

        return PostgresRangeHelpers.TryGetValue(method.Name, out var rangeHelper) ? rangeHelper : null;
    }

    private static string MultiRangeShapeOf(ParameterInfo[] parameters)
    {
        if (parameters.Length == 1)
            return RangeTypeFacts.IsRangeArray(parameters[0].ParameterType) ? "m" : "r";

        if (parameters.Length != 2)
            return string.Empty;

        if (RangeTypeFacts.IsRangeArray(parameters[0].ParameterType))
        {
            if (RangeTypeFacts.IsRangeArray(parameters[1].ParameterType))
                return "mm";

            return RangeTypeFacts.IsRange(parameters[1].ParameterType) ? "mr" : "mv";
        }

        return RangeTypeFacts.IsRangeArray(parameters[1].ParameterType) ? "rm" : string.Empty;
    }

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Method.DeclaringType is { } declaring && typeof(MySqlFunctions).IsAssignableFrom(declaring))
            throw new NotSupportedException(
                $"The {node.Method.Name} function requires a MySQL/MariaDB provider and cannot be evaluated by the in-memory provider.");

        // The SQL Server-only T-SQL functions have no in-memory equivalent; fail with a clear message
        // instead of compiling the marker call (which would invoke a method on the null SqlServer
        // surface).
        if (node.Method.DeclaringType == typeof(SqlServerFunctions))
            throw new NotSupportedException($"The {node.Method.Name} function is not supported by the in-memory provider.");

        // The ClickHouse-only math functions (log2/cbrt/exp2/exp10) have no in-memory equivalent and no
        // cross-provider spelling; reject both overloads before the shared CommonFunctions branch.
        if (node.Method.DeclaringType == typeof(ClickHouseFunctions)
            && node.Method.Name is "log2" or "cbrt" or "exp2" or "exp10")
            throw new NotSupportedException($"The {node.Method.Name} function is not supported by the in-memory provider.");

        // The shared server/connection identity functions have no in-memory equivalent either: reject them
        // explicitly instead of compiling the marker call against the null sentinel surface (which would
        // fault with a NullReferenceException).
        if (SessionInfoFunctionTranslator.IsIdentityFunction(node.Method.DeclaringType, node.Method.Name))
            throw new NotSupportedException($"The {node.Method.Name} function is not supported by the in-memory provider.");

        if (node.Method.DeclaringType == typeof(CommonFunctions))
        {
            if (node.Method.Name == nameof(CommonFunctions.collate) && node.Arguments.Count == 2)
                return Visit(node.Arguments[0])!;

            if (node.Method.Name == nameof(CommonFunctions.not_in)
                && InValues.TryGetArguments(node, out var column, out var values, out var elementType, out _))
                return Expression.Not(Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [elementType],
                    Visit(values)!, Visit(column)!));

            if (LegacySessionAndUuidFunctionNames.Contains(node.Method.Name)
                || PortableBinaryFunctionNames.Contains(node.Method.Name))
                throw new NotSupportedException($"The {node.Method.Name} function is not supported by the in-memory provider.");

            if (Helpers.TryGetValue(node.Method.Name, out var helper))
                return Call(helper, node);
        }
        else if (node.Method.DeclaringType == typeof(SqliteFunctions))
        {
            // The FTS members are SQL-only; fail with a clear message instead of faulting on the null
            // SqlFunctions.Sqlite surface.
            if (SqliteFtsFunctionNames.Contains(node.Method.Name))
                throw new NotSupportedException($"The {node.Method.Name} function is not supported by the in-memory provider.");

            if (node.Method.Name == "ifnull" && node.Arguments.Count == 2)
                return Expression.Coalesce(Visit(node.Arguments[0])!, Visit(node.Arguments[1])!);

            if (node.Method.Name == "if" && node.Arguments.Count == 3)
                return Expression.Condition(Visit(node.Arguments[0])!, Visit(node.Arguments[1])!, Visit(node.Arguments[2])!);

            if (SqliteHelpers.TryGetValue(node.Method.Name, out var sqliteHelper))
                return Call(sqliteHelper, node);

            // Every remaining SQLite member (aggregates such as total/json_group_array, printf, soundex, ...)
            // is SQL-only: fail closed with the shared provider message instead of compiling the call
            // against the null SqlFunctions.Sqlite surface, which would fault with a NullReferenceException.
            throw new NotSupportedException(
                $"The SQLite function '{node.Method.Name}' is not supported by this provider.");
        }
        else if (node.Method.DeclaringType == typeof(PostgresFunctions))
        {
            if (PostgresSqlOnlyScalarFunctionNames.Contains(node.Method.Name))
                throw new NotSupportedException($"The {node.Method.Name} function is not supported by the in-memory provider.");

            if (HasRangeArrayParameter(node))
                return CallMultiRange(node);

            if (node.Method.Name == nameof(PostgresFunctions.range_contains))
                return CallRangeContains(node);

            if (RangeConstructors.Contains(node.Method.Name))
                return CallRangeConstructor(node);

            if (PostgresRangeHelpers.TryGetValue(node.Method.Name, out var rangeHelper))
                return Call(rangeHelper, node);
        }

        return base.VisitMethodCall(node);
    }

    private Expression CallRangeContains(MethodCallExpression node)
    {
        var secondParameter = Parameters(node.Method)[1].ParameterType;
        var isRange = RangeTypeFacts.IsRange(secondParameter);
        var helper = Helper(isRange ? nameof(InMemoryScalarFunctions.RangeContainsRange) : nameof(InMemoryScalarFunctions.RangeContainsValue));
        return Call(helper, node);
    }

    private static bool HasRangeArrayParameter(MethodCallExpression node)
    {
        foreach (var parameter in Parameters(node.Method))
            if (RangeTypeFacts.IsRangeArray(parameter.ParameterType))
                return true;

        return false;
    }

    private static string MultiRangeShape(MethodCallExpression node)
    {
        var parameters = Parameters(node.Method);
        if (parameters.Length == 1)
            return RangeTypeFacts.IsRangeArray(parameters[0].ParameterType) ? "m" : "r";

        if (parameters.Length != 2)
            return string.Empty;

        if (RangeTypeFacts.IsRangeArray(parameters[0].ParameterType))
        {
            if (RangeTypeFacts.IsRangeArray(parameters[1].ParameterType))
                return "mm";

            return RangeTypeFacts.IsRange(parameters[1].ParameterType) ? "mr" : "mv";
        }

        return RangeTypeFacts.IsRangeArray(parameters[1].ParameterType) ? "rm" : string.Empty;
    }

    private Expression CallMultiRange(MethodCallExpression node)
    {
        var key = node.Method.Name + ":" + MultiRangeShape(node);
        if (!MultiRangeHelpers.TryGetValue(key, out var helper))
            throw new NotSupportedException(
                $"The {node.Method.Name} multirange function is not supported by the in-memory provider.");

        return Call(helper, node);
    }

    private Expression CallRangeConstructor(MethodCallExpression node)
    {
        RangeTypeFacts.TryGetRangeBoundType(node.Method.ReturnType, out var boundType);
        var helper = Helper(nameof(InMemoryScalarFunctions.RangeCtor)).MakeGenericMethod(boundType);
        var parameters = Parameters(helper);

        var lower = ConvertArgument(node.Arguments[0], parameters[0].ParameterType);
        var upper = ConvertArgument(node.Arguments[1], parameters[1].ParameterType);
        var bounds = node.Arguments.Count > 2
            ? ConvertArgument(node.Arguments[2], parameters[2].ParameterType)
            : Expression.Constant(null, parameters[2].ParameterType);

        return Expression.Call(helper, lower, upper, bounds);
    }

    private Expression ConvertArgument(Expression argument, Type target)
    {
        var visited = Visit(argument)!;
        return target.IsAssignableFrom(visited.Type) ? visited : Expression.Convert(visited, target);
    }

    private Expression Call(MethodInfo helper, MethodCallExpression node)
    {
        if (helper.IsGenericMethodDefinition)
            helper = helper.MakeGenericMethod(node.Method.GetGenericArguments());

        var parameters = Parameters(helper);
        var arguments = new Expression[node.Arguments.Count];
        for (var (i, cnt) = (0, node.Arguments.Count); i < cnt; i++)
        {
            var argument = Visit(node.Arguments[i])!;
            var target = parameters[i].ParameterType;
            if (!target.IsAssignableFrom(argument.Type))
                argument = Expression.Convert(argument, target);

            arguments[i] = argument;
        }

        return Expression.Call(helper, arguments);
    }

    private static MethodInfo Helper(string name) =>
        typeof(InMemoryScalarFunctions).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public) is { } method
            ? method
            : throw new MissingMethodException(typeof(InMemoryScalarFunctions).FullName, name);
}
