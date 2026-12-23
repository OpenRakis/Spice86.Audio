namespace Spice86.Audio.Tests.Backend;

using System.Diagnostics;

using FluentAssertions;

using Spice86.Audio.Backend.Audio;
using Spice86.Audio.Filters;

using Xunit;

/// <summary>
/// Tests for non-blocking writes to the dummy player, which paces them like a real device.
/// </summary>
public class DummyAudioPlayerTest {
    [Fact]
    public async Task AsyncWrites_AreAcceptedAtPlaybackSpeed() {
        using AudioPlayer player = CreatePlayer();
        float[] tenMilliseconds = new float[480 * 2];
        Stopwatch stopwatch = Stopwatch.StartNew();

        for (int i = 0; i < 20; i++) {
            (await player.WaitForSpaceAsync(tenMilliseconds.Length)).Should().BeTrue();
            player.TryWriteData(tenMilliseconds).Should().Be(tenMilliseconds.Length);
        }

        // The last write is accepted when the 19 before it have played.
        stopwatch.ElapsedMilliseconds.Should().BeGreaterThanOrEqualTo(180);
    }

    [Fact]
    public void TryWriteData_WhilePreviousDataPlays_AcceptsNothing() {
        using AudioPlayer player = CreatePlayer();
        player.TryWriteData(new float[48000 * 2]).Should().Be(48000 * 2);

        player.TryWriteData(new float[2]).Should().Be(0);
    }

    [Fact]
    public async Task WaitForSpaceAsync_AfterDispose_ReturnsFalse() {
        AudioPlayer player = CreatePlayer();
        player.Dispose();

        (await player.WaitForSpaceAsync(2)).Should().BeFalse();
        player.TryWriteData(new float[2]).Should().Be(0);
    }

    [Fact]
    public async Task WaitForSpaceAsync_WhenDisposedDuringTheWait_ReturnsFalse() {
        AudioPlayer player = CreatePlayer();
        player.TryWriteData(new float[48000 * 2 * 60]);
        Task<bool> wait = player.WaitForSpaceAsync(2);

        player.Dispose();

        (await wait.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeFalse();
    }

    [Fact]
    public async Task WaitForSpaceAsync_WhenCancelledDuringTheWait_Throws() {
        using AudioPlayer player = CreatePlayer();
        player.TryWriteData(new float[48000 * 2 * 60]);
        using CancellationTokenSource cancellation = new();
        Task<bool> wait = player.WaitForSpaceAsync(2, cancellation.Token);

        cancellation.Cancel();

        await wait.Invoking(task => task.WaitAsync(TimeSpan.FromSeconds(5)))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    private static AudioPlayer CreatePlayer() =>
        new AudioPlayerFactory(AudioEngine.Dummy).CreatePlayer(48000, 0, 0, false);
}
