using System.Reflection;

namespace Hearthpulse.Tests;

/// <summary>
/// What a test that returns nothing runs under, in both suites: its end must not get lost (<see cref="PostedWork"/>).
/// The tests here return nothing on purpose.
/// </summary>
public sealed class PostedWorkTests
{
    private const int Attempts = 5_000;

    /// <summary>
    /// On whatever context the suite runs this test under, so it also fails when the framework is not registered: xUnit's
    /// own context loses its end here within a hundred attempts (6 runs of 6).
    /// </summary>
    [Fact]
    public void The_end_is_not_lost_when_two_callbacks_are_posted_at_once()
    {
        var context = SynchronizationContext.Current!.GetType();
        var lost = AttemptThatNeverEnds(context.GetConstructors()[0], context.GetMethod(nameof(PostedWork.WaitForCompletionAsync))!);

        Assert.True(lost is null, $"{context.Name}: attempt {lost} of {Attempts} still waits with no work left");
    }

    [Fact]
    public void A_fact_runs_under_posted_work() => Assert.IsType<PostedWork>(SynchronizationContext.Current);

    [Theory]
    [InlineData(1)]
    public void A_theory_row_runs_under_posted_work(int row) =>
        Assert.IsType<PostedWork>(row > 0 ? SynchronizationContext.Current : null);

    /// <summary>Rows xUnit cannot serialize are one case with a runner of its own.</summary>
    [Theory]
    [MemberData(nameof(Unserializable))]
    public void A_theory_found_as_one_case_runs_under_posted_work(object row) =>
        Assert.IsType<PostedWork>(row is Held ? SynchronizationContext.Current : null);

    public static TheoryData<object> Unserializable => [new Held()];

    [Fact]
    public void The_end_waits_for_everything_posted_and_started()
    {
        var held = new Held();
        var work = new PostedWork(held);
        Assert.True(work.WaitForCompletionAsync().IsCompleted);

        work.Post(_ => { }, null);
        work.OperationStarted();
        var end = work.WaitForCompletionAsync();
        held.Run();
        Assert.False(end.IsCompleted);

        work.OperationCompleted();
        Assert.True(end.IsCompleted);
    }

    [Fact]
    public void The_end_brings_the_first_exception_of_a_callback()
    {
        var held = new Held();
        var work = new PostedWork(held);
        var first = new InvalidOperationException("first");
        work.Post(_ => throw first, null);
        work.Post(_ => throw new InvalidOperationException("second"), null);
        var end = work.WaitForCompletionAsync();
        held.Run();

        Assert.True(end.IsCompleted);
        Assert.Same(first, Result(end));
        Assert.Same(first, Result(work.WaitForCompletionAsync()));
    }

    private static Exception? Result(Task<Exception?> end) => end.GetAwaiter().GetResult();

    /// <summary>
    /// Two posting threads and the waiter leave each attempt together, spinning rather than woken: the posts have to meet
    /// within nanoseconds. Callbacks run on the poster, so no attempt depends on a free thread of the pool. The time limit
    /// ends the hunt early on a busy machine; it decides nothing.
    /// </summary>
    private static int? AttemptThatNeverEnds(ConstructorInfo create, MethodInfo wait)
    {
        var inline = new Inline();
        var limit = Environment.TickCount64 + 3000;
        SynchronizationContext context = inline;
        int attempt = 0, posted = 0;
        void Post()
        {
            for (var i = 1; i <= Attempts; i++)
            {
                var spin = new SpinWait();
                int now;
                while ((now = Volatile.Read(ref attempt)) < i)
                {
                    spin.SpinOnce(sleep1Threshold: -1);
                }

                if (now == int.MaxValue)
                {
                    return;
                }

                context.Post(_ => { }, null);
                Interlocked.Increment(ref posted);
            }
        }

        Thread[] posters = [new(Post) { IsBackground = true }, new(Post) { IsBackground = true }];
        Array.ForEach(posters, p => p.Start());
        try
        {
            for (var i = 1; i <= Attempts && Environment.TickCount64 < limit; i++)
            {
                context = (SynchronizationContext)create.Invoke([inline]);
                posted = 0;
                Volatile.Write(ref attempt, i);
                Thread.SpinWait(i % 32);
                var end = (Task)wait.Invoke(context, null)!;
                SpinWait.SpinUntil(() => Volatile.Read(ref posted) == 2);
                if (!end.IsCompleted && !SpinWait.SpinUntil(() => end.IsCompleted, TimeSpan.FromSeconds(10)))
                {
                    return i;
                }
            }

            return null;
        }
        finally
        {
            Volatile.Write(ref attempt, int.MaxValue);
            Array.ForEach(posters, p => p.Join());
        }
    }

    /// <summary>Runs a callback on the thread that posts it.</summary>
    private sealed class Inline : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => d(state);
    }

    /// <summary>Keeps callbacks until the test runs them.</summary>
    private sealed class Held : SynchronizationContext
    {
        private readonly Queue<Action> _posted = new();

        public override void Post(SendOrPostCallback d, object? state) => _posted.Enqueue(() => d(state));

        public void Run()
        {
            while (_posted.TryDequeue(out var callback))
            {
                callback();
            }
        }
    }
}
