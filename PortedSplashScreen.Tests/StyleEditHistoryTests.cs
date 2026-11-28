using PortedSplashScreen.Services;

namespace PortedSplashScreen.Tests;

public class StyleEditHistoryTests
{
    [Fact]
    public void Push_IgnoresEmptySnapshot()
    {
        var history = new StyleEditHistory();

        history.Push("");
        history.Push(null!);

        Assert.False(history.CanUndo);
        Assert.Equal(0, history.UndoCount);
    }

    [Fact]
    public void Push_IgnoresDuplicateOfLatest()
    {
        var history = new StyleEditHistory();

        history.Push("a");
        history.Push("a");

        Assert.Equal(1, history.UndoCount);
    }

    [Fact]
    public void Push_AllowsSameSnapshotAfterAnotherStep()
    {
        var history = new StyleEditHistory();

        history.Push("a");
        history.Push("b");
        history.Push("a");

        Assert.Equal(3, history.UndoCount);
    }

    [Fact]
    public void TryUndo_ReturnsPreviousSnapshotAndMovesCurrentToRedo()
    {
        var history = new StyleEditHistory();
        history.Push("before");

        Assert.True(history.TryUndo("after", out var snapshot));

        Assert.Equal("before", snapshot);
        Assert.False(history.CanUndo);
        Assert.True(history.CanRedo);
        Assert.Equal(1, history.RedoCount);
    }

    [Fact]
    public void TryRedo_RestoresSnapshotAndMovesCurrentBackToUndo()
    {
        var history = new StyleEditHistory();
        history.Push("before");
        history.TryUndo("after", out _);

        Assert.True(history.TryRedo("before", out var snapshot));

        Assert.Equal("after", snapshot);
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void UndoAndRedo_RoundTripsMultipleSteps()
    {
        var history = new StyleEditHistory();
        history.Push("v1");
        history.Push("v2");
        history.Push("v3");

        Assert.True(history.TryUndo("v4", out var first));
        Assert.True(history.TryUndo(first, out var second));
        Assert.Equal("v3", first);
        Assert.Equal("v2", second);

        Assert.True(history.TryRedo(second, out var redo1));
        Assert.True(history.TryRedo(redo1, out var redo2));
        Assert.Equal("v3", redo1);
        Assert.Equal("v4", redo2);
    }

    [Fact]
    public void TryUndo_ReturnsFalseWhenEmpty()
    {
        var history = new StyleEditHistory();

        Assert.False(history.TryUndo("current", out var snapshot));
        Assert.Equal("", snapshot);
    }

    [Fact]
    public void TryRedo_ReturnsFalseWhenEmpty()
    {
        var history = new StyleEditHistory();

        Assert.False(history.TryRedo("current", out var snapshot));
        Assert.Equal("", snapshot);
    }

    [Fact]
    public void Push_ClearsRedoHistory()
    {
        var history = new StyleEditHistory();
        history.Push("v1");
        history.TryUndo("v2", out _);
        Assert.True(history.CanRedo);

        history.Push("other");

        Assert.False(history.CanRedo);
        Assert.Equal(0, history.RedoCount);
    }

    [Fact]
    public void Push_KeepsOnlyLatestMaxSteps()
    {
        var history = new StyleEditHistory();
        for (var i = 0; i < StyleEditHistory.MaxSteps + 5; i++)
        {
            history.Push("v" + i);
        }

        Assert.Equal(StyleEditHistory.MaxSteps, history.UndoCount);

        // 最旧的 5 份已被丢弃，最后一次撤销应回到第 5 份快照
        var current = "current";
        string snapshot = "";
        for (var i = 0; i < StyleEditHistory.MaxSteps; i++)
        {
            Assert.True(history.TryUndo(current, out snapshot));
            current = snapshot;
        }

        Assert.Equal("v5", snapshot);
        Assert.False(history.CanUndo);
    }
}
