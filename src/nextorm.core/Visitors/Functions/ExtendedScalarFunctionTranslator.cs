using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Translates the extended scalar function library of <see cref="CommonFunctions"/>: the additional
/// math functions (<c>asin</c>, <c>cbrt</c>, <c>mod</c>, ...), the string
/// functions (<c>split_part</c>, <c>lpad</c>, <c>initcap</c>, ...), the POSIX regular-expression
/// functions (<c>regexp_replace</c>/<c>regexp_like</c>/<c>regexp_substr</c>/...), the date/time
/// functions (<c>age</c>, <c>make_time</c>/<c>make_timestamp</c>, <c>date_bin</c>, <c>to_char</c>,
/// <c>extract</c>, ...), the cryptographic hashes
/// (<c>digest</c>/<c>sha224</c>/<c>sha256</c>/<c>sha384</c>/<c>sha512</c>), the runtime settings
/// (<c>current_setting</c>/<c>set_config</c>), the sequence functions
/// (<c>nextval</c>/<c>setval</c>/<c>currval</c>/<c>lastval</c>) and <c>num_nulls</c>/<c>num_nonnulls</c>.
/// <para>
/// The whole surface is guarded by <see cref="ISqlDialect.SupportsExtendedScalarFunctions"/>
/// (PostgreSQL opts in today); a provider that does not support it fails with a clear message instead
/// of emitting invalid SQL.
/// </para>
/// </summary>
internal static class ExtendedScalarFunctionTranslator
{
    /// <summary>
    /// Members refused for a demonstrated server limitation. The refusal is raised before the dialect
    /// gate, so every provider gets the precise technical reason instead of SQL the pinned PostgreSQL
    /// server would reject. <c>casefold</c> arrived in PostgreSQL 18; <c>gamma</c>, <c>tgamma</c> and
    /// <c>lgamma</c> exist in no PostgreSQL release — all four are absent from <c>pg_proc</c> on 17.11
    /// and fail with <c>42883</c>. The one-argument <c>to_ascii</c> exists but raises <c>0A000</c> from
    /// a UTF8 database, so only the two-argument (explicit-encoding) forms are delivered. <c>crc32</c>
    /// and <c>crc32c</c> are PostgreSQL 18 functions, absent from 17.11; <c>pg_sleep</c>,
    /// <c>pg_sleep_for</c> and <c>pg_sleep_until</c> return <c>void</c>, for which the expression model
    /// has no faithful projection. <c>jsonb_populate_record_valid</c> takes an <c>anyelement</c> base row
    /// whose composite type a CLR type cannot name. The key is the member name together with its arity,
    /// because <c>to_ascii</c> is refused for one shape only.
    /// </summary>
    private static readonly Dictionary<(string Name, int Arity), string> Refused = new()
    {
        [(nameof(PostgresFunctions.casefold), 1)] =
            "The casefold function is refused: it was introduced in PostgreSQL 18 and does not exist on the " +
            "pinned 17.11 server (absent from pg_proc; the name fails with 42883), so no SQL that executes " +
            "on the target server can be emitted.",
        [(nameof(PostgresFunctions.gamma), 1)] =
            "The gamma function is refused: it does not exist on the pinned PostgreSQL 17.11 server (absent " +
            "from pg_proc and from the PG17 mathematical-functions table; the name fails with 42883), so no " +
            "SQL that executes on the target server can be emitted.",
        [(nameof(PostgresFunctions.tgamma), 1)] =
            "The tgamma function is refused: it does not exist on the pinned PostgreSQL 17.11 server (absent " +
            "from pg_proc and from the PG17 mathematical-functions table; the name fails with 42883), so no " +
            "SQL that executes on the target server can be emitted.",
        [(nameof(PostgresFunctions.lgamma), 1)] =
            "The lgamma function is refused: it does not exist on the pinned PostgreSQL 17.11 server (absent " +
            "from pg_proc and from the PG17 mathematical-functions table; the name fails with 42883), so no " +
            "SQL that executes on the target server can be emitted.",
        [(nameof(PostgresFunctions.to_ascii), 1)] =
            "The one-argument to_ascii function is refused: PostgreSQL 17 supports the conversion only " +
            "from LATIN1, LATIN2, LATIN9 and WIN1250, and the pinned fixture database is UTF8, so the " +
            "form raises 0A000; use to_ascii(value, encoding).",
        [(nameof(PostgresFunctions.crc32), 1)] =
            "The crc32 function is refused: it was introduced in PostgreSQL 18 and does not exist on " +
            "the pinned 17.11 server (absent from pg_proc; the name fails with 42883), so no SQL that " +
            "executes on the target server can be emitted.",
        [(nameof(PostgresFunctions.crc32c), 1)] =
            "The crc32c function is refused: it was introduced in PostgreSQL 18 and does not exist on " +
            "the pinned 17.11 server (absent from pg_proc; the name fails with 42883), so no SQL that " +
            "executes on the target server can be emitted.",
        [(nameof(PostgresFunctions.pg_sleep), 1)] =
            "The pg_sleep function is refused: it returns void, and the expression model has no " +
            "void-typed projection, so no faithful CLR result exists; a fabricated value is never " +
            "returned.",
        [(nameof(PostgresFunctions.pg_sleep_for), 1)] =
            "The pg_sleep_for function is refused: it returns void, and the expression model has no " +
            "void-typed projection, so no faithful CLR result exists; a fabricated value is never " +
            "returned.",
        [(nameof(PostgresFunctions.pg_sleep_until), 1)] =
            "The pg_sleep_until function is refused: it returns void, and the expression model has no " +
            "void-typed projection, so no faithful CLR result exists; a fabricated value is never " +
            "returned.",
        [(nameof(PostgresFunctions.jsonb_populate_record_valid), 2)] =
            "The jsonb_populate_record_valid function is refused: its first argument is an anyelement " +
            "base row that a CLR type cannot name, and without a base row the server raises 0A000 " +
            "(could not determine row type for result of jsonb_populate_record).",
        [(nameof(PostgresFunctions.pg_get_expr), 2)] = PostgresFunctions.GetExprRefusal,
        [(nameof(PostgresFunctions.pg_get_expr), 3)] = PostgresFunctions.GetExprRefusal,
        [(nameof(PostgresFunctions.pg_get_constraintdef), 1)] = PostgresFunctions.GetConstraintdefRefusal,
        [(nameof(PostgresFunctions.pg_get_constraintdef), 2)] = PostgresFunctions.GetConstraintdefRefusal
    };

    private static readonly HashSet<string> MathFunctions = new(StringComparer.Ordinal)
    {
        nameof(PostgresFunctions.asin), nameof(PostgresFunctions.acos), nameof(PostgresFunctions.atan),
        nameof(PostgresFunctions.atan2), nameof(PostgresFunctions.cbrt), nameof(PostgresFunctions.sinh),
        nameof(PostgresFunctions.cosh), nameof(PostgresFunctions.tanh), nameof(PostgresFunctions.asinh),
        nameof(PostgresFunctions.acosh), nameof(PostgresFunctions.atanh), nameof(PostgresFunctions.random),
        nameof(PostgresFunctions.log), nameof(PostgresFunctions.gcd),
        nameof(PostgresFunctions.lcm), nameof(PostgresFunctions.factorial), nameof(PostgresFunctions.width_bucket)
    };

    private static readonly HashSet<string> DirectFunctions = new(StringComparer.Ordinal)
    {
        nameof(PostgresFunctions.split_part), nameof(PostgresFunctions.strpos),
        nameof(PostgresFunctions.initcap),
        nameof(PostgresFunctions.overlay), nameof(PostgresFunctions.md5),
        nameof(PostgresFunctions.regexp_replace), nameof(PostgresFunctions.regexp_like),
        nameof(PostgresFunctions.regexp_split_to_array), nameof(PostgresFunctions.regexp_count),
        nameof(PostgresFunctions.regexp_instr), nameof(PostgresFunctions.regexp_substr),
        nameof(PostgresFunctions.justify_days),
        nameof(PostgresFunctions.justify_hours), nameof(PostgresFunctions.to_char), nameof(PostgresFunctions.to_date),
        nameof(PostgresFunctions.to_number), nameof(PostgresFunctions.to_timestamp), nameof(PostgresFunctions.timezone),
        nameof(PostgresFunctions.make_time), nameof(PostgresFunctions.make_timestamp),
        nameof(PostgresFunctions.age), nameof(PostgresFunctions.current_setting),
        nameof(PostgresFunctions.set_config)
    };

    private static readonly HashSet<string> KeywordFunctions = new(StringComparer.Ordinal)
    {
        nameof(PostgresFunctions.current_date), nameof(PostgresFunctions.current_time),
        nameof(PostgresFunctions.localtime), nameof(PostgresFunctions.localtimestamp),
        nameof(PostgresFunctions.current_role), nameof(PostgresFunctions.current_catalog)
    };

    private static readonly HashSet<string> VariadicFunctions = new(StringComparer.Ordinal)
    {
        nameof(PostgresFunctions.format),
        nameof(PostgresFunctions.num_nulls), nameof(PostgresFunctions.num_nonnulls)
    };

    private static readonly HashSet<string> TextSearchFunctions = new(StringComparer.Ordinal)
    {
        nameof(PostgresFunctions.to_tsvector), nameof(PostgresFunctions.to_tsquery),
        nameof(PostgresFunctions.plainto_tsquery), nameof(PostgresFunctions.phraseto_tsquery),
        nameof(PostgresFunctions.websearch_to_tsquery), nameof(PostgresFunctions.ts_rank),
        nameof(PostgresFunctions.ts_rank_cd), nameof(PostgresFunctions.ts_headline)
    };

    /// <summary>Translates an extended scalar call; returns <c>false</c> when it is not one of them.</summary>
    internal static bool TryTranslate(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        var name = node.Method.Name;

        if (node.Method.DeclaringType == typeof(SqlFunctions)
            && name is nameof(SqlFunctions.VectorDistance) or nameof(SqlFunctions.VectorSearchDistance)
                or nameof(SqlFunctions.VectorSearchEuclideanProjection))
        {
            var isSearchDistance = name == nameof(SqlFunctions.VectorSearchDistance);
            if (!visitor.Dialect.SupportsVectorSearch)
            {
                var unsupportedReason = visitor.Dialect.SqlServerFunctions?.GetUnsupportedReason("vector_distance")
                    ?? visitor.Dialect.VectorSearchUnsupportedReason;
                throw new NotSupportedException(
                    unsupportedReason
                    ?? $"Vector distance and nearest-neighbor search are not supported by the {visitor.Dialect.GetType().Name} provider.");
            }

            // ClickHouse approximate-Euclidean exact projection (corrective-2): the Float64
            // arrayMap operand form is never served the index-internal squared distance, so
            // the projection recomputes true L2 whether or not the ORDER BY index substitutes.
            if (name == nameof(SqlFunctions.VectorSearchEuclideanProjection))
            {
                if (!SqlSourceRenderer.IsClickHouseDialect(visitor.Dialect))
                    throw new NotSupportedException(
                        "The exact Euclidean projection form is supported only by the ClickHouse provider.");

                if (!visitor.IsParamMode)
                {
                    visitor.NeedAliasForColumn = true;
                    var builder = visitor.Builder!;
                    builder.Append("L2Distance(arrayMap(x -> toFloat64(x), ");
                    AppendVectorOperand(visitor, node.Arguments[0]);
                    builder.Append("), arrayMap(x -> toFloat64(x), ");
                    AppendVectorOperand(visitor, node.Arguments[1]);
                    builder.Append("))");
                }
                else
                {
                    AppendVectorOperand(visitor, node.Arguments[0]);
                    AppendVectorOperand(visitor, node.Arguments[1]);
                }

                return true;
            }

            var metricExpression = TypeFacts.UnwrapConvert(node.Arguments[2]);
            if (metricExpression is not ConstantExpression { Value: VectorDistanceMetric metric })
                throw new NotSupportedException(
                    "SqlFunctions.VectorDistance requires a constant VectorDistanceMetric so the provider can select the matching operator.");

            var exactSearch = false;
            var exactPostgresSearch = false;
            var searchMode = VectorSearchMode.Exact;
            if (isSearchDistance)
            {
                var modeExpression = TypeFacts.UnwrapConvert(node.Arguments[3]);
                if (modeExpression is not ConstantExpression { Value: VectorSearchMode mode })
                    throw new NotSupportedException(
                        "VectorSearch requires a constant VectorSearchMode so the provider can preserve the requested search semantics.");

                searchMode = mode;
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

                if (visitor.IsParamMode)
                {
                    visitor.Visit(node.Arguments[0]);
                    visitor.Visit(node.Arguments[1]);
                }
                else
                {
                    visitor.NeedAliasForColumn = true;
                    visitor.Builder!.Append(sqlServerFunctions.Render(
                        "vector_distance",
                        [
                            $"'{sqlServerMetric}'",
                            visitor.VisitToString(node.Arguments[0]),
                            visitor.VisitToString(node.Arguments[1])
                        ]));
                }

                return true;
            }

            if (SqlSourceRenderer.IsClickHouseDialect(visitor.Dialect))
            {
                if (isSearchDistance && searchMode == VectorSearchMode.Approximate && metric == VectorDistanceMetric.DotProduct)
                    throw new NotSupportedException(
                        $"ClickHouse vector search metric '{metric}' with mode '{searchMode}' is not supported: " +
                        "the ClickHouse 25.8 vector_similarity index supports only cosineDistance and L2Distance, " +
                        "so a dotProduct index search has no eligible ANN form on the pinned baseline. Use mode 'Exact' for DotProduct.");

                var clickHouseFunction = metric switch
                {
                    VectorDistanceMetric.Cosine => "cosineDistance",
                    VectorDistanceMetric.Euclidean => "L2Distance",
                    VectorDistanceMetric.DotProduct => "dotProduct",
                    _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "The vector distance metric is not supported.")
                };
                // Exact search wraps the native call in toFloat64(...): the wrapped ORDER BY
                // expression does not match the bare distance-function template ClickHouse uses to
                // engage a vector_similarity index, so an exact topK stays a true filtered topK even
                // when an ANN index is present. Approximate search keeps the bare call, which is the
                // index-eligible form. DotProduct is negated in both forms because the shared
                // distance contract is the negative inner product (lower is nearer).
                var wrapExact = isSearchDistance && exactSearch;
                if (!visitor.IsParamMode)
                {
                    if (wrapExact)
                        visitor.Builder!.Append("toFloat64(");
                    if (metric == VectorDistanceMetric.DotProduct)
                        visitor.Builder!.Append('-');
                }
                EmitVectorFunction(visitor, clickHouseFunction, [node.Arguments[0], node.Arguments[1]]);
                if (!visitor.IsParamMode && wrapExact)
                    visitor.Builder!.Append(')');
                return true;
            }

            if (SqlSourceRenderer.IsMariaDbDialect(visitor.Dialect))
            {
                if (metric == VectorDistanceMetric.DotProduct)
                    throw new NotSupportedException(
                        "MariaDB vector search metric 'DotProduct' is not supported: MariaDB provides " +
                        "VEC_DISTANCE_EUCLIDEAN and VEC_DISTANCE_COSINE only and has no dot-product distance " +
                        "function, so no substitute metric or distance SQL is emitted. Use metric 'Euclidean' or 'Cosine'.");

                var mariaDbFunction = metric switch
                {
                    VectorDistanceMetric.Cosine => "vec_distance_cosine",
                    VectorDistanceMetric.Euclidean => "vec_distance_euclidean",
                    _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "The vector distance metric is not supported.")
                };

                // Exact search wraps the native call in cast(... as double): the wrapped ORDER BY
                // expression does not match the bare VEC_DISTANCE_*(...) template MariaDB uses to
                // engage a VECTOR index (probed on MariaDB 12.2.2: the bare form selected the
                // VECTOR index, the cast-wrapped form filesorted), so an exact topK stays a true
                // topK even when a VECTOR index is present. Approximate search keeps the bare
                // call, which is the index-eligible ORDER BY ... LIMIT form (LIMIT comes from the
                // generic VectorSearch translation); the optimizer still decides whether a
                // matching VECTOR index exists and is selected.
                var wrapExact = isSearchDistance && searchMode == VectorSearchMode.Exact;
                if (!visitor.IsParamMode)
                {
                    if (wrapExact)
                        visitor.Builder!.Append(visitor.Kw("cast("));
                    visitor.Builder!.Append(mariaDbFunction).Append('(');
                }

                AppendMariaDbVectorOperand(visitor, node.Arguments[0]);
                if (!visitor.IsParamMode)
                    visitor.Builder!.Append(", ");
                AppendMariaDbVectorOperand(visitor, node.Arguments[1]);

                if (!visitor.IsParamMode)
                {
                    visitor.Builder!.Append(')');
                    if (wrapExact)
                        visitor.Builder!.Append(visitor.Kw(" as double)"));
                }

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
                EmitVectorFunction(visitor, functionName, [node.Arguments[0], node.Arguments[1]]);
                return true;
            }

            var sqlOperator = metric switch
            {
                VectorDistanceMetric.Cosine => "<=>",
                VectorDistanceMetric.Euclidean => "<->",
                VectorDistanceMetric.DotProduct => "<#>",
                _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "The vector distance metric is not supported.")
            };
            EmitVectorOperator(visitor, sqlOperator, node.Arguments[0], node.Arguments[1]);
            return true;
        }

        if (name is nameof(PostgresFunctions.l2_distance) or nameof(PostgresFunctions.cosine_distance)
            or nameof(PostgresFunctions.negative_inner_product) or nameof(PostgresFunctions.l1_distance)
            or nameof(PostgresFunctions.hamming_distance) or nameof(PostgresFunctions.jaccard_distance)
            or nameof(PostgresFunctions.vector_add) or nameof(PostgresFunctions.vector_subtract)
            or nameof(PostgresFunctions.vector_multiply) or nameof(PostgresFunctions.vector_concat)
            or nameof(PostgresFunctions.vector_dims) or nameof(PostgresFunctions.vector_norm)
            or nameof(PostgresFunctions.l2_norm) or nameof(PostgresFunctions.l2_normalize)
            or nameof(PostgresFunctions.subvector) or nameof(PostgresFunctions.binary_quantize))
        {
            if (!visitor.Dialect.SupportsExtendedScalarFunctions)
                throw new NotSupportedException("pgvector functions require PostgreSQL.");

            if (name is nameof(PostgresFunctions.l2_distance) or nameof(PostgresFunctions.cosine_distance)
                or nameof(PostgresFunctions.negative_inner_product) or nameof(PostgresFunctions.l1_distance)
                or nameof(PostgresFunctions.hamming_distance) or nameof(PostgresFunctions.jaccard_distance)
                or nameof(PostgresFunctions.vector_add) or nameof(PostgresFunctions.vector_subtract)
                or nameof(PostgresFunctions.vector_multiply) or nameof(PostgresFunctions.vector_concat))
            {
                var sqlOperator = name switch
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
                    _ => "||"
                };
                EmitVectorOperator(visitor, sqlOperator, node.Arguments[0], node.Arguments[1]);
            }
            else
            {
                // binary_quantize is the one two-type-parameter marker: the extra argument names the
                // provider-side bit type and never reaches SQL.
                EmitVectorFunction(visitor, name, name == nameof(PostgresFunctions.binary_quantize)
                    ? new[] { node.Arguments[0] }
                    : node.Arguments);
            }

            return true;
        }

        if (node.Method.DeclaringType == typeof(PostgresFunctions)
            && name == nameof(PostgresFunctions.casefold)
            && visitor.Dialect.ScalarFunctions?.Supports("casefold") == true)
        {
            EmitCastArgument(visitor, "casefold", node.Arguments, 0, "text");
            return true;
        }

        if (node.Method.DeclaringType == typeof(PostgresFunctions)
            && name is (nameof(PostgresFunctions.crc32) or nameof(PostgresFunctions.crc32c))
            && visitor.Dialect.ScalarFunctions?.Supports(name) == true)
        {
            EmitCastArgument(visitor, name, node.Arguments, 0, "bytea");
            return true;
        }

        ThrowIfRefused(node);

        if (name == nameof(PostgresFunctions.error_on_null))
        {
            if (visitor.Dialect is not SqlDialectBase { SupportsErrorOnNull: true })
                throw new NotSupportedException("error_on_null requires a PostgreSQL dialect configured for version 19 or later.");

            SqlOperandTranslator.EmitFunction(visitor, name, node.Arguments);
            return true;
        }

        if (name is nameof(PostgresFunctions.tid_block) or nameof(PostgresFunctions.tid_offset))
        {
            if (visitor.Dialect is not SqlDialectBase { SupportsTidAccessors: true })
                throw new NotSupportedException("TID accessors require a PostgreSQL dialect configured for version 19 or later.");

            EmitCastArgument(visitor, name, node.Arguments, 0, "tid");
            return true;
        }

        if (MathFunctions.Contains(name))
        {
            RequireExtended(visitor);
            if (name == nameof(PostgresFunctions.random) && node.Arguments.Count == 2)
                EmitTemporalRandom(visitor, node);
            else
                EmitMath(visitor, name, node.Arguments);
            return true;
        }

        if (KeywordFunctions.Contains(name))
        {
            RequireExtended(visitor);
            if (!visitor.IsParamMode)
            {
                visitor.NeedAliasForColumn = true;
                visitor.Builder!.Append(name);
            }

            return true;
        }

        if (name == nameof(PostgresFunctions.pg_typeof))
        {
            RequireExtended(visitor);
            EmitPgTypeOf(visitor, node.Arguments);
            return true;
        }

        if (VariadicFunctions.Contains(name))
        {
            RequireExtended(visitor);
            var leading = name is nameof(PostgresFunctions.concat_ws) or nameof(PostgresFunctions.format) ? 1 : 0;
            SqlOperandTranslator.EmitFunction(visitor, name, ArgumentFlattener.Flatten(node.Arguments, leading));
            return true;
        }

        if (name == nameof(PostgresFunctions.make_interval))
        {
            RequireExtended(visitor);
            EmitMakeInterval(visitor, node.Arguments);
            return true;
        }

        if (name == nameof(PostgresFunctions.date_bin))
        {
            RequireExtended(visitor);
            EmitCastArgument(visitor, "date_bin", node.Arguments, 0, "interval");
            return true;
        }

        if (name is nameof(PostgresFunctions.nextval) or nameof(PostgresFunctions.setval)
            or nameof(PostgresFunctions.currval))
        {
            RequireExtended(visitor);
            EmitCastArgument(visitor, name, node.Arguments, 0, "regclass");
            return true;
        }

        if (name == nameof(PostgresFunctions.lastval))
        {
            RequireExtended(visitor);
            SqlOperandTranslator.EmitFunction(visitor, "lastval", node.Arguments);
            return true;
        }

        if (node.Method.DeclaringType == typeof(PostgresFunctions)
            && name is (nameof(PostgresFunctions.crc32_bigint) or nameof(PostgresFunctions.crc32c_bigint)))
        {
            var sqlName = name == nameof(PostgresFunctions.crc32_bigint) ? "crc32" : "crc32c";
            if (visitor.Dialect.ScalarFunctions?.Supports(sqlName) != true)
                throw new NotSupportedException($"The {sqlName} function requires an explicit PostgreSQL 18 or later dialect.");

            EmitCastArgument(visitor, sqlName, node.Arguments, 0, "bytea");
            return true;
        }

        if (DirectFunctions.Contains(name))
        {
            RequireExtended(visitor);
            SqlOperandTranslator.EmitFunction(visitor, name, node.Arguments);
            return true;
        }

        if (TextSearchFunctions.Contains(name))
        {
            RequireTextSearch(visitor);
            SqlOperandTranslator.EmitFunction(visitor, name, node.Arguments);
            return true;
        }

        if (name == nameof(PostgresFunctions.ts_match))
        {
            RequireTextSearch(visitor);
            SqlOperandTranslator.EmitOperator(visitor, "@@", node.Arguments[0], node.Arguments[1]);
            return true;
        }

        if (name == nameof(PostgresFunctions.setseed))
        {
            if (!visitor.Dialect.SupportsRandomSeed)
                throw new NotSupportedException("The random seed function (setseed) requires PostgreSQL.");

            SqlOperandTranslator.EmitFunction(visitor, "setseed", node.Arguments);
            return true;
        }

        if (name is nameof(PostgresFunctions.digest) or nameof(PostgresFunctions.sha256)
            or nameof(PostgresFunctions.sha224) or nameof(PostgresFunctions.sha384)
            or nameof(PostgresFunctions.sha512))
        {
            if (!visitor.Dialect.SupportsCryptoFunctions)
                throw new NotSupportedException("The cryptographic hash functions (digest/sha256/sha224/sha384/sha512) require PostgreSQL.");

            EmitCrypto(visitor, name, node.Arguments);
            return true;
        }

        return false;
    }

    /// <summary>
    /// <c>pg_typeof(value)</c> returns the <c>regtype</c> OID type, which the driver cannot read as a
    /// string, so it is cast to the dialect's text type.
    /// </summary>
    private static void EmitPgTypeOf(BaseExpressionVisitor visitor, IReadOnlyList<Expression> args)
    {
        if (visitor.IsParamMode)
        {
            for (var (i, cnt) = (0, args.Count); i < cnt; i++)
                visitor.Visit(args[i]);

            return;
        }

        visitor.NeedAliasForColumn = true;
        visitor.Builder!.Append(visitor.Kw("cast(pg_typeof(")).Append(visitor.VisitToString(args[0]))
            .Append(visitor.Kw(") as ")).Append(visitor.Dialect.MakeTypeName(typeof(string))).Append(')');
    }

    /// <summary>
    /// Renders <c>make_interval(years, months, weeks, days, hours, mins, secs)</c>. The C# surface has no
    /// <c>weeks</c> parameter, so a literal <c>0</c> is inserted in its position; otherwise the remaining
    /// arguments would shift and denote different units.
    /// </summary>
    private static void EmitMakeInterval(BaseExpressionVisitor visitor, IReadOnlyList<Expression> args)
    {
        if (visitor.IsParamMode)
        {
            for (var (i, cnt) = (0, args.Count); i < cnt; i++)
                visitor.Visit(args[i]);

            return;
        }

        visitor.NeedAliasForColumn = true;
        var builder = visitor.Builder!;
        builder.Append("make_interval(");

        for (var (i, cnt) = (0, args.Count); i < cnt; i++)
        {
            if (i == 2)
                builder.Append(", 0");

            if (i > 0)
                builder.Append(", ");

            builder.Append(visitor.VisitToString(args[i]));
        }

        builder.Append(')');
    }

    /// <summary>
    /// Renders <c>digest(data, type)</c>/<c>sha256(data)</c>. An inline <c>byte[]</c> construction is
    /// bound as one whole-array parameter through <see cref="SqlOperandTranslator.AppendArrayOperand"/>
    /// (ordinary traversal would emit its bytes as concatenated integer literals); every other argument
    /// — a captured array, a runtime parameter, a column, a text value or the digest algorithm — is
    /// rendered directly, so its existing emission is preserved.
    /// </summary>
    private static void EmitCrypto(BaseExpressionVisitor visitor, string name, IReadOnlyList<Expression> args)
    {
        if (visitor.IsParamMode)
        {
            for (var (i, cnt) = (0, args.Count); i < cnt; i++)
            {
                if (IsInlineByteArrayArgument(args, i))
                    SqlOperandTranslator.AppendArrayOperand(visitor, args[i]);
                else
                    visitor.Visit(args[i]);
            }

            return;
        }

        visitor.NeedAliasForColumn = true;
        var builder = visitor.Builder!;
        builder.Append(name).Append('(');

        for (var (i, cnt) = (0, args.Count); i < cnt; i++)
        {
            if (i > 0) builder.Append(", ");

            if (IsInlineByteArrayArgument(args, i))
                SqlOperandTranslator.AppendArrayOperand(visitor, args[i]);
            else
                builder.Append(visitor.VisitToString(args[i]));
        }

        builder.Append(')');
    }

    /// <summary>
    /// True for an inline <c>byte[]</c> construction — an array initializer or an array-bounds
    /// <c>new byte[n]</c>, possibly wrapped in a conversion — in a binary crypto position. Only the
    /// first argument qualifies, which is the sole argument of the SHA functions and the data argument
    /// of <c>digest(data, type)</c>; the algorithm argument and <c>digest(string, string)</c> keep
    /// their current emission.
    /// </summary>
    private static bool IsInlineByteArrayArgument(IReadOnlyList<Expression> args, int index)
    {
        if (index != 0)
            return false;

        var argument = TypeFacts.UnwrapConvert(args[index]);
        return argument is NewArrayExpression && argument.Type == typeof(byte[]);
    }

    /// <summary>
    /// Renders a pgvector operator. An operand that does not reference the query parameter (a captured
    /// variable, a constant or a composed value) is cast to its own PostgreSQL type: the driver binds
    /// pgvector values as untyped text, and an <c>unknown</c> operand does not resolve between the
    /// <c>vector</c>, <c>halfvec</c> and <c>sparsevec</c> overloads.
    /// </summary>
    private static void EmitVectorOperator(BaseExpressionVisitor visitor, string sqlOperator, Expression left, Expression right)
    {
        if (!visitor.IsParamMode)
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append('(');
        }

        AppendVectorOperand(visitor, left);

        if (!visitor.IsParamMode)
            visitor.Builder!.Append(' ').Append(sqlOperator).Append(' ');

        AppendVectorOperand(visitor, right);

        if (!visitor.IsParamMode)
            visitor.Builder!.Append(')');
    }

    /// <summary>Renders a pgvector function call, applying the operand cast rule of <see cref="EmitVectorOperator"/>.</summary>
    private static void EmitVectorFunction(BaseExpressionVisitor visitor, string name, IReadOnlyList<Expression> args)
    {
        if (!visitor.IsParamMode)
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append(name).Append('(');
        }

        for (var (i, cnt) = (0, args.Count); i < cnt; i++)
        {
            if (!visitor.IsParamMode && i > 0)
                visitor.Builder!.Append(", ");

            AppendVectorOperand(visitor, args[i]);
        }

        if (!visitor.IsParamMode)
            visitor.Builder!.Append(')');
    }

    /// <summary>
    /// Renders one MariaDB vector operand. In parameter mode the operand is visited so a captured
    /// value binds as one parameter (the MariaDB provider packs it to float32 bytes). In literal
    /// mode a column operand renders as the column and a captured value keeps its parameter
    /// placeholder — only a compile-time constant vector renders inline, as the packed hex literal
    /// <c>X'...'</c> MariaDB accepts for VECTOR operands (the text form <c>'[1,2,3]'</c> is rejected
    /// by the server, errors 1292/4079, probed on MariaDB 12.2.2). Intercepting captured members
    /// here would inline their values into prepared SQL and break parameter alignment.
    /// </summary>
    private static void AppendMariaDbVectorOperand(BaseExpressionVisitor visitor, Expression operand)
    {
        if (!visitor.IsParamMode
            && TypeFacts.UnwrapConvert(operand) is ConstantExpression { Value: IVectorValue vector })
        {
            visitor.Builder!.Append(MariaDbVectorBytes.ToHexLiteral(vector));
            return;
        }

        SqlOperandTranslator.AppendArgument(visitor, operand);
    }

    private static void AppendVectorOperand(BaseExpressionVisitor visitor, Expression operand)
    {
        var realType = Nullable.GetUnderlyingType(operand.Type) ?? operand.Type;
        if (!visitor.IsParamMode
            && !operand.Has<ParameterExpression>()
            && TypeFacts.IsPostgresVectorType(realType))
        {
            var typeName = visitor.Dialect.MakeTypeName(realType);
            // PostgreSQL bit strings and their arrays are left uncast: the type name carries no length,
            // so `cast(x as bit)` would narrow the value to one bit (and `bit[]` to one bit per element).
            // The bit operators are unambiguous without the cast.
            if (typeName is "vector" or "halfvec" or "sparsevec" or "vector[]" or "halfvec[]" or "sparsevec[]")
            {
                visitor.Builder!.Append(visitor.Kw("cast("));
                SqlOperandTranslator.AppendArgument(visitor, operand);
                visitor.Builder!.Append(visitor.Kw(" as ")).Append(typeName).Append(')');
                return;
            }
        }

        SqlOperandTranslator.AppendArgument(visitor, operand);
    }

    /// <summary>
    /// Renders a function over the given arguments, casting the argument at <paramref name="index"/> to
    /// <paramref name="castType"/> when PostgreSQL does not coerce its untyped text form implicitly.
    /// </summary>
    private static void EmitCastArgument(BaseExpressionVisitor visitor, string name, IReadOnlyList<Expression> args, int index, string castType)
    {
        if (visitor.IsParamMode)
        {
            for (var (i, cnt) = (0, args.Count); i < cnt; i++)
                visitor.Visit(args[i]);

            return;
        }

        visitor.NeedAliasForColumn = true;
        var builder = visitor.Builder!;
        builder.Append(name).Append('(');

        for (var (i, cnt) = (0, args.Count); i < cnt; i++)
        {
            if (i > 0) builder.Append(", ");

            if (i == index)
            {
                builder.Append(visitor.Kw("cast("));
                SqlOperandTranslator.AppendArgument(visitor, args[i]);
                builder.Append(visitor.Kw(" as ")).Append(castType).Append(')');
            }
            else
            {
                SqlOperandTranslator.AppendArgument(visitor, args[i]);
            }
        }

        builder.Append(')');
    }

    private static void EmitTemporalRandom(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        if (visitor.Dialect is not SqlDialectBase { SupportsTemporalRandom: true })
            throw new NotSupportedException("Temporal random(min, max) requires a PostgreSQL dialect configured for version 19 or later.");

        var args = node.Arguments;
        if (visitor.IsParamMode)
        {
            foreach (var argument in args)
                SqlOperandTranslator.AppendArgument(visitor, argument);
            return;
        }

        var type = node.Type == typeof(DateOnly?) ? "date"
            : node.Type == typeof(DateTime?) ? "timestamp"
            : "timestamptz";
        visitor.NeedAliasForColumn = true;
        var builder = visitor.Builder!;
        builder.Append("random(");
        for (var i = 0; i < args.Count; i++)
        {
            if (i > 0)
                builder.Append(", ");
            builder.Append(visitor.Kw("cast("));
            SqlOperandTranslator.AppendArgument(visitor, args[i]);
            builder.Append(visitor.Kw(" as ")).Append(type).Append(')');
        }
        builder.Append(')');
    }

    private static void EmitMath(BaseExpressionVisitor visitor, string name, IReadOnlyList<Expression> args)
    {
        if (visitor.IsParamMode)
        {
            for (var (i, cnt) = (0, args.Count); i < cnt; i++)
                visitor.Visit(args[i]);

            return;
        }

        visitor.NeedAliasForColumn = true;
        var sqlArgs = new string[args.Count];
        for (var (i, cnt) = (0, args.Count); i < cnt; i++)
            sqlArgs[i] = visitor.VisitToString(args[i]);

        visitor.Builder!.Append(visitor.Dialect.MakeMathFunction(name, sqlArgs));
    }

    /// <summary>
    /// Raises the recorded refusal for a <see cref="PostgresFunctions"/> member whose name and arity are
    /// listed in <see cref="Refused"/>. Called by every translator that can reach such a member, so the
    /// failure happens while the query is prepared and no SQL is emitted.
    /// </summary>
    internal static bool TryGetRefusal(MethodInfo method, int arity, out string refusal, ISqlDialect? dialect = null)
    {
        refusal = "";
        if (method.DeclaringType != typeof(PostgresFunctions)
            || !Refused.TryGetValue((method.Name, arity), out refusal!))
            return false;
        if (dialect?.ScalarFunctions?.Supports(method.Name) == true
            && method.Name is (nameof(PostgresFunctions.casefold) or nameof(PostgresFunctions.crc32)
                or nameof(PostgresFunctions.crc32c)))
            return false;
        return true;
    }

    internal static void ThrowIfRefused(MethodCallExpression node)
    {
        if (TryGetRefusal(node.Method, node.Arguments.Count, out var refusal))
            throw new NotSupportedException(refusal);
    }

    internal static void RequireExtended(BaseExpressionVisitor visitor)
    {
        if (!visitor.Dialect.SupportsExtendedScalarFunctions)
            throw new NotSupportedException(
                "The extended scalar function library is not supported by this provider: these functions require PostgreSQL.");
    }

    internal static void RequireTextSearch(BaseExpressionVisitor visitor)
    {
        if (!visitor.Dialect.SupportsTextSearchFunctions)
            throw new NotSupportedException(
                "The native text-search functions (to_tsvector/to_tsquery/ts_rank/ts_headline/@@) require PostgreSQL.");
    }
}
