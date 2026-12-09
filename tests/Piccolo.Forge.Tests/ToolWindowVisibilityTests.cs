using Piccolo.Forge.Model;
using Piccolo.Forge.Mvvm;
using Xunit;

namespace Piccolo.Forge.Tests;

/// <summary>验证 Forge 布局状态如何交付给停靠面板内容。</summary>
public sealed class ToolWindowVisibilityTests
{
    private sealed class PanelContent : IToolWindowVisibilityAware
    {
        public List<bool> Changes { get; } = [];

        public void OnToolWindowVisibilityChanged(bool isVisible) => Changes.Add(isVisible);
    }

    [Fact]
    public void Visibility_tracks_open_slots_independently_of_focus_and_window_type()
    {
        var shell = new ToolWindowShellViewModel();
        var left = shell.Add("left", "Left", ToolWindowAnchor.Left);
        var right = shell.Add("right", "Right", ToolWindowAnchor.Right);
        var replacement = shell.Add("replacement", "Replacement", ToolWindowAnchor.Left);
        var content = new PanelContent();
        left.Content = content;
        var events = new List<bool>();
        left.VisibilityChanged += (_, _) => events.Add(left.IsOpen);

        shell.Open(left.Id);
        shell.Open(right.Id);
        Assert.False(left.IsActive);
        Assert.True(left.IsOpen);
        Assert.Equal([true], events);
        Assert.Equal([false, true], content.Changes);

        // 同一停靠位切换窗口，旧内容被隐藏；其他边仍保持打开。
        shell.Open(replacement.Id);
        Assert.True(right.IsOpen);
        Assert.False(left.IsOpen);
        shell.Close(replacement.Id);
        shell.Open(left.Id);

        // 在停靠和浮动之间移动仍有视口，只有隐藏浮窗才发出暂停通知。
        Assert.True(shell.Manager.SetType(left.Id, ToolWindowType.Floating));
        Assert.True(left.IsOpen);
        shell.Close(left.Id);

        Assert.Equal([true, false, true, false], events);
        Assert.Equal([false, true, false, true, false], content.Changes);
    }

    [Fact]
    public void Lazy_content_receives_current_visibility_once_created()
    {
        var shell = new ToolWindowShellViewModel();
        var content = new PanelContent();
        var calls = 0;
        var vm = shell.Add("chart", "Chart", ToolWindowAnchor.Bottom, () =>
        {
            calls++;
            return content;
        });

        // 弹出、收起本身不读取内容；实际呈现时读取才创建。
        shell.Open(vm.Id);
        shell.Close(vm.Id);
        Assert.Equal(0, calls);

        // 模拟绑定在 IsOpen 变为 true 时立即读取内容，只应收到一次恢复通知。
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ToolWindowViewModel.IsOpen) && vm.IsOpen)
            {
                Assert.Same(content, vm.Content);
            }
        };
        shell.Open(vm.Id);
        Assert.Equal([true], content.Changes);
        shell.Close(vm.Id);
        Assert.Equal([true, false], content.Changes);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void Replacing_visible_content_notifies_old_and_new_instances()
    {
        var shell = new ToolWindowShellViewModel();
        var vm = shell.Add("tool", "Tool", ToolWindowAnchor.Left);
        shell.Open(vm.Id);
        var first = new PanelContent();
        var second = new PanelContent();
        vm.Content = first;
        vm.Content = second;

        Assert.Equal([true, false], first.Changes);
        Assert.Equal([true], second.Changes);
    }
}
