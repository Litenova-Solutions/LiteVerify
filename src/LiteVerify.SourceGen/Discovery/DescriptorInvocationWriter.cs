using System.Globalization;
using System.Text;
using LiteVerify.SourceGen.Discovery.Models;

namespace LiteVerify.SourceGen.Discovery;

/// <summary>
///     Emits zero-reflection <c>InvokeAsync</c> lambda bodies for compiled <c>TestDescriptor</c> entries.
/// </summary>
internal static class DescriptorInvocationWriter
{
    /// <summary>
    ///     Emits the <c>InvokeAsync = ... { ... },</c> property assignment, omitting the <c>async</c>
    ///     state machine for synchronous <see langword="void" /> tests that require no awaits.
    /// </summary>
    /// <param name="sb">The destination source builder.</param>
    /// <param name="method">The discovered method model.</param>
    /// <param name="caseArgs">Optional explicit case arguments.</param>
    /// <param name="caseSource">Optional case-source model supplying <c>__rowCopy</c>.</param>
    /// <param name="indent">Leading indentation string.</param>
    public static void EmitInvokeAsync(
        StringBuilder sb,
        DiscoveredMethodModel method,
        EquatableArray<string>? caseArgs,
        CaseSourceModel? caseSource,
        string indent)
    {
        var bodyBuilder = new StringBuilder(256);
        var needsAsync = EmitInvocationBody(bodyBuilder, method, caseArgs, caseSource, indent + "    ");

        var isStatic = caseSource is null;
        var prefix = (isStatic, needsAsync) switch
        {
            (true, true) => "static async ctx =>",
            (true, false) => "static ctx =>",
            (false, true) => "async ctx =>",
            (false, false) => "ctx =>",
        };

        sb.AppendLine($"{indent}InvokeAsync = {prefix}");
        sb.AppendLine($"{indent}{{");
        sb.Append(bodyBuilder);
        sb.AppendLine($"{indent}}},");
    }

    private static bool EmitInvocationBody(
        StringBuilder sb,
        DiscoveredMethodModel method,
        EquatableArray<string>? caseArgs,
        CaseSourceModel? caseSource,
        string indent)
    {
        var emittedAwait = false;
        var leasedFixtureVars = new Dictionary<int, string>();
        var serviceIndex = 0;
        var caseArgIndex = 0;
        var argExpressions = new List<string>(method.Parameters.Length);

        foreach (var param in method.Parameters)
        {
            switch (param.Kind)
            {
                case ParameterKind.FixtureLease:
                    var bindingIndex = FindFixtureBindingIndex(method.Fixtures, param.LeaseStateFullName);
                    if (bindingIndex >= 0)
                    {
                        if (!leasedFixtureVars.TryGetValue(bindingIndex, out var leaseVar))
                        {
                            leaseVar = $"__lease{bindingIndex}";
                            var binding = method.Fixtures[bindingIndex];
                            sb.AppendLine(
                                $"{indent}await using var {leaseVar} = await ctx.Fixtures.LeaseAsync<{binding.FixtureTypeFullName}, {binding.FixtureStateFullName}>((IsolationMode){binding.IsolationMode}, ctx.CancellationToken).ConfigureAwait(false);");
                            leasedFixtureVars[bindingIndex] = leaseVar;
                            emittedAwait = true;
                        }

                        argExpressions.Add(leaseVar);
                    }
                    else
                    {
                        argExpressions.Add($"default({param.FullName})!");
                    }

                    break;
                case ParameterKind.SimulatedClock:
                    argExpressions.Add("ctx.Clock ?? throw new InvalidOperationException(\"SimulatedClock was not initialized.\")");
                    break;
                case ParameterKind.PropertyContext:
                    argExpressions.Add("ctx.Property ?? throw new InvalidOperationException(\"PropertyContext was not initialized.\")");
                    break;
                case ParameterKind.SimulationContext:
                    argExpressions.Add("ctx.Simulation ?? throw new InvalidOperationException(\"SimulationContext was not initialized.\")");
                    break;
                case ParameterKind.ExecutionContext:
                    argExpressions.Add("ctx");
                    break;
                case ParameterKind.CancellationToken:
                    argExpressions.Add("ctx.CancellationToken");
                    break;
                case ParameterKind.CaseValue:
                    argExpressions.Add(FormatCaseValueArgument(param, caseArgs, caseSource, ref caseArgIndex));
                    break;
                case ParameterKind.Service:
                    var varName = $"__svc{serviceIndex++}";
                    if (param.ImplementsAsyncDisposable)
                    {
                        sb.AppendLine($"{indent}await using var {varName} = ctx.GetRequiredService<{param.FullName}>();");
                        emittedAwait = true;
                    }
                    else if (param.ImplementsDisposable)
                    {
                        sb.AppendLine($"{indent}using var {varName} = ctx.GetRequiredService<{param.FullName}>();");
                    }
                    else
                    {
                        sb.AppendLine($"{indent}var {varName} = ctx.GetRequiredService<{param.FullName}>();");
                    }

                    argExpressions.Add(varName);
                    break;
            }
        }

        string target;
        if (method.IsStatic)
        {
            target = method.StaticCallTypeFullName;
        }
        else
        {
            if (method.TargetImplementsAsyncDisposable)
            {
                sb.AppendLine($"{indent}await using var __target = new {method.TargetTypeFullName}();");
                emittedAwait = true;
            }
            else if (method.TargetImplementsDisposable)
            {
                sb.AppendLine($"{indent}using var __target = new {method.TargetTypeFullName}();");
            }
            else
            {
                sb.AppendLine($"{indent}var __target = new {method.TargetTypeFullName}();");
            }

            target = "__target";
        }

        var call = $"{target}.{method.MethodName}({string.Join(", ", argExpressions)})";
        if (method.ReturnKind is ReturnKind.Task or ReturnKind.ValueTask)
        {
            sb.AppendLine($"{indent}await {call}.ConfigureAwait(false);");
            return true;
        }

        sb.AppendLine($"{indent}{call};");
        if (!emittedAwait)
        {
            sb.AppendLine($"{indent}return global::System.Threading.Tasks.ValueTask.CompletedTask;");
            return false;
        }

        return true;
    }

    private static string FormatCaseValueArgument(
        ParameterModel param,
        EquatableArray<string>? caseArgs,
        CaseSourceModel? caseSource,
        ref int caseArgIndex)
    {
        if (caseSource is not null)
        {
            var expr = FormatCaseSourceArgument(param.FullName, caseSource.RowKind, caseArgIndex);
            caseArgIndex++;
            return expr;
        }

        if (caseArgs is { } supplied)
        {
            if (param.IsParams && param.ParamsElementFullName is not null)
            {
                var remainingCount = supplied.Length - caseArgIndex;
                if (remainingCount <= 0)
                {
                    return param.IsParamsArray
                        ? $"global::System.Array.Empty<{param.ParamsElementFullName}>()"
                        : "[]";
                }

                if (remainingCount == 1 && supplied[caseArgIndex].StartsWith("new ", StringComparison.Ordinal))
                {
                    var single = supplied[caseArgIndex];
                    caseArgIndex++;
                    return $"({param.FullName})({single})";
                }

                var items = new string[remainingCount];
                for (var i = 0; i < remainingCount; i++)
                {
                    items[i] = $"({param.ParamsElementFullName})({supplied[caseArgIndex + i]})";
                }

                caseArgIndex = supplied.Length;
                return param.IsParamsArray
                    ? $"new {param.ParamsElementFullName}[] {{ {string.Join(", ", items)} }}"
                    : $"[{string.Join(", ", items)}]";
            }

            if (caseArgIndex < supplied.Length)
            {
                var arg = supplied[caseArgIndex];
                caseArgIndex++;
                return $"({param.FullName})({arg})";
            }
        }

        if (param.HasDefaultValue && param.DefaultValueExpression is not null)
        {
            return $"({param.FullName})({param.DefaultValueExpression})";
        }

        return $"default({param.FullName})!";
    }

    private static string FormatCaseSourceArgument(string paramTypeFullName, CaseSourceKind rowKind, int index)
    {
        return rowKind switch
        {
            CaseSourceKind.ObjectArray => $"(({paramTypeFullName})__rowCopy[{index}]!)",
            CaseSourceKind.Tuple => $"({paramTypeFullName})__rowCopy.{GetTupleItemAccess(index)}",
            _ => $"({paramTypeFullName})__rowCopy",
        };
    }

    private static string GetTupleItemAccess(int index)
    {
        var sb = new StringBuilder();
        var remaining = index;
        while (remaining >= 7)
        {
            sb.Append("Rest.");
            remaining -= 7;
        }

        sb.Append("Item");
        sb.Append((remaining + 1).ToString(CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    private static int FindFixtureBindingIndex(
        EquatableArray<FixtureBindingModel> fixtures,
        string? leaseStateFullName)
    {
        if (leaseStateFullName is null)
        {
            return -1;
        }

        for (var i = 0; i < fixtures.Length; i++)
        {
            if (string.Equals(fixtures[i].FixtureStateFullName, leaseStateFullName, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
