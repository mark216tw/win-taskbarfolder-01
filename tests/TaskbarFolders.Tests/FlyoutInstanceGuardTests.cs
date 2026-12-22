using Mark.TaskbarFolders.Services;

namespace TaskbarFolders.Tests;

public sealed class FlyoutInstanceGuardTests
{
    [Fact]
    public void BuildName_IsStableAndDistinct()
    {
        var first = FlyoutInstanceGuard.BuildName("gaming");
        var second = FlyoutInstanceGuard.BuildName("gaming");
        var other = FlyoutInstanceGuard.BuildName("work");

        Assert.Equal(first, second);
        Assert.NotEqual(first, other);
        Assert.StartsWith(@"Local\TaskbarFolders.Flyout.", first);
    }

    [Fact]
    public void TryAcquire_ThenRelease_AllowsReacquire()
    {
        var groupId = Guid.NewGuid().ToString("N");

        Assert.True(FlyoutInstanceGuard.TryAcquire(groupId));
        FlyoutInstanceGuard.Release();
        Assert.True(FlyoutInstanceGuard.TryAcquire(groupId));
        FlyoutInstanceGuard.Release();
    }

    [Fact]
    public void TryAcquire_SameProcessIsIdempotent()
    {
        var groupId = Guid.NewGuid().ToString("N");

        Assert.True(FlyoutInstanceGuard.TryAcquire(groupId));
        Assert.True(FlyoutInstanceGuard.TryAcquire(groupId));
        FlyoutInstanceGuard.Release();
    }

    [Fact]
    public async Task TrySignalClose_InvokesRegisteredHandler()
    {
        var groupId = Guid.NewGuid().ToString("N");
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Assert.True(FlyoutInstanceGuard.TryAcquire(groupId));
        try
        {
            FlyoutInstanceGuard.RegisterCloseHandler(groupId, () => closed.TrySetResult());
            Assert.True(FlyoutInstanceGuard.TrySignalClose(groupId));
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            FlyoutInstanceGuard.Release();
        }
    }

    [Fact]
    public void DeactivatedCloseMarker_SuppressesOnlyWithinWindowAndConsumesOnce()
    {
        var groupId = Guid.NewGuid().ToString("N");
        var tempDir = Path.Combine(Path.GetTempPath(), "TaskbarFolders.Tests." + Guid.NewGuid().ToString("N"));
        try
        {
            var baseTicks = DateTime.UtcNow.Ticks;
            FlyoutInstanceGuard.RecordDeactivatedClose(groupId, tempDir, baseTicks);

            Assert.True(FlyoutInstanceGuard.ConsumeRecentDeactivatedClose(
                groupId,
                TimeSpan.FromMilliseconds(600),
                tempDir,
                baseTicks + TimeSpan.FromMilliseconds(200).Ticks));

            Assert.False(FlyoutInstanceGuard.ConsumeRecentDeactivatedClose(
                groupId,
                TimeSpan.FromMilliseconds(600),
                tempDir,
                baseTicks + TimeSpan.FromMilliseconds(250).Ticks));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void DeactivatedCloseMarker_ExpiredReturnsFalseAndDoesNotAffectOtherGroup()
    {
        var groupA = Guid.NewGuid().ToString("N");
        var groupB = Guid.NewGuid().ToString("N");
        var tempDir = Path.Combine(Path.GetTempPath(), "TaskbarFolders.Tests." + Guid.NewGuid().ToString("N"));
        try
        {
            var baseTicks = DateTime.UtcNow.Ticks;
            FlyoutInstanceGuard.RecordDeactivatedClose(groupA, tempDir, baseTicks);

            Assert.False(FlyoutInstanceGuard.ConsumeRecentDeactivatedClose(
                groupB,
                TimeSpan.FromMilliseconds(600),
                tempDir,
                baseTicks + TimeSpan.FromMilliseconds(100).Ticks));

            Assert.False(FlyoutInstanceGuard.ConsumeRecentDeactivatedClose(
                groupA,
                TimeSpan.FromMilliseconds(600),
                tempDir,
                baseTicks + TimeSpan.FromMilliseconds(700).Ticks));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
