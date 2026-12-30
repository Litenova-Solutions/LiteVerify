using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Outcomes;

namespace LiteVerify.Execution;

/// <summary>
///     Executes <c>[Theorem]</c> descriptors and classifies SMT refutations structurally.
/// </summary>
internal sealed class TheoremTestExecutor
{
    /// <summary>
    ///     Executes a <c>[Theorem]</c> descriptor using the provided execution context.
    /// </summary>
    /// <param name="descriptor">The theorem descriptor.</param>
    /// <param name="context">The active test execution context.</param>
    /// <param name="failOnSkip">Whether skips fail the test under strict mode.</param>
    /// <param name="cancellationToken">Cancels the theorem proof invocation when signaled.</param>
    /// <returns>The theorem outcome paired with captured logs and artifacts.</returns>
    public static async ValueTask<(TestOutcome Outcome, IReadOnlyList<string> Logs, IReadOnlyList<TestArtifact> Artifacts)> ExecuteAsync(
        TestDescriptor descriptor,
        TestExecutionContext context,
        bool failOnSkip,
        CancellationToken cancellationToken)
    {
        try
        {
            await descriptor.InvokeAsync(context).ConfigureAwait(false);
            return (new TestOutcome.Passed { Summary = "Proved (UNSAT)." }, context.Logs, context.Artifacts);
        }
        catch (TestSkippedException ex)
        {
            return (TestExecutor.CreateSkippedOutcome(ex, failOnSkip), context.Logs, context.Artifacts);
        }
        catch (TheoremRefutedException ex)
        {
            return (
                new TestOutcome.Refuted
                {
                    Message = ex.Message,
                    Counterexample = ex.Counterexample,
                },
                context.Logs,
                context.Artifacts);
        }
        catch (AssertionException ex)
        {
            return (new TestOutcome.Failed { Message = ex.Message, Exception = ex }, context.Logs, context.Artifacts);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (new TestOutcome.Failed { Message = $"{ex.GetType().Name}: {ex.Message}", Exception = ex }, context.Logs, context.Artifacts);
        }
    }
}
