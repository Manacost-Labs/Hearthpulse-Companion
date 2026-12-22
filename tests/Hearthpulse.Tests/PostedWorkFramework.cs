using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Xunit.Abstractions;
using Xunit.Sdk;

#if PRESENTATION_TESTS
[assembly: TestFramework("Hearthpulse.Tests.PostedWorkFramework", "Hearthpulse.Presentation.Tests")]
#else
[assembly: TestFramework("Hearthpulse.Tests.PostedWorkFramework", "Hearthpulse.Tests")]
#endif

namespace Hearthpulse.Tests;

/// <summary>
/// xUnit's own framework with one step replaced, in both suites: a test that returns nothing runs under
/// <see cref="PostedWork"/>. xUnit has no smaller seam: the classes below only carry its test cases to that step.
/// </summary>
public sealed class PostedWorkFramework(IMessageSink messages) : XunitTestFramework(messages)
{
    protected override ITestFrameworkExecutor CreateExecutor(AssemblyName assemblyName) =>
        new Executor(assemblyName, SourceInformationProvider, DiagnosticMessageSink);

    private sealed class Executor(AssemblyName assembly, ISourceInformationProvider sources, IMessageSink diagnostics)
        : XunitTestFrameworkExecutor(assembly, sources, diagnostics)
    {
        protected override void RunTestCases(IEnumerable<IXunitTestCase> testCases, IMessageSink executionMessageSink,
            ITestFrameworkExecutionOptions executionOptions) =>
            base.RunTestCases([.. testCases.Select(c => new Case(c))], executionMessageSink, executionOptions);
    }

    /// <summary>The test case xUnit found, run by the runners below; a kind of case with a runner of its own keeps it.</summary>
    [SuppressMessage("Extensibility", "xUnit3001", Justification = "Made for a run and never serialized: the case it holds is")]
    private sealed class Case(IXunitTestCase found) : LongLivedMarshalByRefObject, IXunitTestCase
    {
        public string DisplayName => found.DisplayName;

        public string SkipReason => found.SkipReason;

        public ISourceInformation SourceInformation
        {
            get => found.SourceInformation;
            set => found.SourceInformation = value;
        }

        public ITestMethod TestMethod => found.TestMethod;

        public object[] TestMethodArguments => found.TestMethodArguments;

        public Dictionary<string, List<string>> Traits => found.Traits;

        public string UniqueID => found.UniqueID;

        public Exception InitializationException => found.InitializationException;

        public IMethodInfo Method => found.Method;

        public int Timeout => found.Timeout;

        public void Deserialize(IXunitSerializationInfo info) => found.Deserialize(info);

        public void Serialize(IXunitSerializationInfo info) => found.Serialize(info);

        public Task<RunSummary> RunAsync(IMessageSink diagnosticMessageSink, IMessageBus messageBus, object[] constructorArguments,
            ExceptionAggregator aggregator, CancellationTokenSource cancellationTokenSource)
        {
            if (found.GetType() == typeof(XunitTheoryTestCase))
            {
                return new TheoryRunner(found, constructorArguments, diagnosticMessageSink, messageBus, aggregator, cancellationTokenSource).RunAsync();
            }

            return found.GetType() == typeof(XunitTestCase)
                ? new CaseRunner(found, constructorArguments, messageBus, aggregator, cancellationTokenSource).RunAsync()
                : found.RunAsync(diagnosticMessageSink, messageBus, constructorArguments, aggregator, cancellationTokenSource);
        }
    }

    private sealed class CaseRunner(IXunitTestCase testCase, object[] constructorArguments, IMessageBus bus,
        ExceptionAggregator aggregator, CancellationTokenSource cancellation)
        : XunitTestCaseRunner(testCase, testCase.DisplayName, testCase.SkipReason, constructorArguments, testCase.TestMethodArguments,
            bus, aggregator, cancellation)
    {
        protected override XunitTestRunner CreateTestRunner(ITest test, IMessageBus messageBus, Type testClass, object[] constructorArguments,
            MethodInfo testMethod, object[] testMethodArguments, string skipReason,
            IReadOnlyList<BeforeAfterTestAttribute> beforeAfterAttributes, ExceptionAggregator aggregator,
            CancellationTokenSource cancellationTokenSource) =>
            new TestRunner(test, messageBus, testClass, constructorArguments, testMethod, testMethodArguments, skipReason,
                beforeAfterAttributes, new ExceptionAggregator(aggregator), cancellationTokenSource);
    }

    private sealed class TheoryRunner(IXunitTestCase testCase, object[] constructorArguments, IMessageSink diagnostics, IMessageBus bus,
        ExceptionAggregator aggregator, CancellationTokenSource cancellation)
        : XunitTheoryTestCaseRunner(testCase, testCase.DisplayName, testCase.SkipReason, constructorArguments, diagnostics, bus,
            aggregator, cancellation)
    {
        protected override XunitTestRunner CreateTestRunner(ITest test, IMessageBus messageBus, Type testClass, object[] constructorArguments,
            MethodInfo testMethod, object[] testMethodArguments, string skipReason,
            IReadOnlyList<BeforeAfterTestAttribute> beforeAfterAttributes, ExceptionAggregator aggregator,
            CancellationTokenSource cancellationTokenSource) =>
            new TestRunner(test, messageBus, testClass, constructorArguments, testMethod, testMethodArguments, skipReason,
                beforeAfterAttributes, new ExceptionAggregator(aggregator), cancellationTokenSource);
    }

    private sealed class TestRunner(ITest test, IMessageBus bus, Type testClass, object[] constructorArguments, MethodInfo testMethod,
        object[] testMethodArguments, string skipReason, IReadOnlyList<BeforeAfterTestAttribute> beforeAfter,
        ExceptionAggregator aggregator, CancellationTokenSource cancellation)
        : XunitTestRunner(test, bus, testClass, constructorArguments, testMethod, testMethodArguments, skipReason, beforeAfter,
            aggregator, cancellation)
    {
        protected override Task<decimal> InvokeTestMethodAsync(ExceptionAggregator aggregator) =>
            new Invoker(Test, MessageBus, TestClass, ConstructorArguments, TestMethod, TestMethodArguments, BeforeAfterAttributes,
                aggregator, CancellationTokenSource).RunAsync();
    }

    private sealed class Invoker(ITest test, IMessageBus bus, Type testClass, object[] constructorArguments, MethodInfo testMethod,
        object[] testMethodArguments, IReadOnlyList<BeforeAfterTestAttribute> beforeAfter, ExceptionAggregator aggregator,
        CancellationTokenSource cancellation)
        : XunitTestInvoker(test, bus, testClass, constructorArguments, testMethod, testMethodArguments, beforeAfter, aggregator,
            cancellation)
    {
        private SynchronizationContext? _runners;

        protected override Task BeforeTestMethodInvokedAsync()
        {
            _runners = SynchronizationContext.Current;
            return base.BeforeTestMethodInvokedAsync();
        }

        /// <summary>xUnit waits for a task a test returns, and for its own context's event only when there is none.</summary>
        protected override object? CallTestMethod(object testClassInstance)
        {
            if (TestMethod.ReturnType != typeof(void))
            {
                return base.CallTestMethod(testClassInstance);
            }

            var xunits = SynchronizationContext.Current;
            var posted = new PostedWork(_runners);
            SynchronizationContext.SetSynchronizationContext(posted);
            try
            {
                base.CallTestMethod(testClassInstance);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(xunits);
            }

            return EndAsync(posted);
        }

        private static async Task EndAsync(PostedWork posted)
        {
            if (await posted.WaitForCompletionAsync().ConfigureAwait(false) is { } failure)
            {
                ExceptionDispatchInfo.Throw(failure);
            }
        }
    }
}
