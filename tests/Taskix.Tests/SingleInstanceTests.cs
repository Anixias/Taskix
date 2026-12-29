using Taskix.App;

namespace Taskix.Tests;

public sealed class SingleInstanceTests : IDisposable
{
	private readonly TestHome _home = new();

	public void Dispose() => _home.Dispose();

	[Fact]
	public void ASecondLaunchActivatesTheFirstForTheSameBoard()
	{
		var board = Path.Combine(_home.Folder, "taskix.db");
		using var activated = new ManualResetEventSlim();
		var first = SingleInstance.Acquire(board, activated.Set);
		Assert.NotNull(first);

		Assert.Null(SingleInstance.Acquire(board.ToUpperInvariant(), () => Assert.Fail("The second launch must not run.")));
		Assert.True(activated.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken), "The first instance was not asked to come forward.");

		using (var other = SingleInstance.Acquire(Path.Combine(_home.Folder, "other", "taskix.db"), () => { }))
			Assert.NotNull(other);

		first.Dispose();
		using var next = SingleInstance.Acquire(board, () => { });
		Assert.NotNull(next);
	}
}
