using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Piccolo.Forge.Avalonia;
using Piccolo.Forge.Model;
using Piccolo.Forge.Mvvm;
using Piccolo.Forge.Themes;
using Xunit;

namespace Piccolo.Forge.Tests;

/// <summary>分类只改变「更多」菜单的呈现，工具窗口仍由当前外壳延迟创建和激活。</summary>
public class ForgeMoreMenuPathTests
{
    [Fact]
    public void Paths_validate_groups_and_snapshot_the_supplied_sequence()
    {
        Assert.Throws<ArgumentException>(() => new ForgeMoreMenuGroup("  "));
        Assert.Throws<ArgumentException>(() => new ForgeMoreMenuGroup("标题", key: " "));
        Assert.Throws<ArgumentNullException>(() => new ForgeMoreMenuPath(null!));
        Assert.Throws<ArgumentNullException>(() => new ForgeMoreMenuPath([null!]));
        var source = new List<ForgeMoreMenuGroup> { new("A/B") };
        var path = new ForgeMoreMenuPath(source);
        source.Clear();
        Assert.Equal("A/B", Assert.Single(path.Groups).Key);
    }

    [AvaloniaFact]
    public void Direct_items_and_groups_share_stable_sibling_order_and_hide_empty_branches()
    {
        var shell = Hidden("B", "C", "A", "Direct", "First", "Other");
        shell.Add("Pinned", "条带上", ToolWindowAnchor.Left);
        var queried = new List<string>();
        var items = new ObservableCollection<object>();
        var flyout = new MenuFlyout { ItemsSource = items };
        ForgeMoreMenuPath? PathFor(string id)
        {
            queried.Add(id);
            var common = new ForgeMoreMenuGroup("分析", 10, separatorBefore: true);
            return id switch
            {
                "B" or "C" => new([common, new("曲线", 1)], order: 2),
                "A" => new([common, new("曲线", 1)], order: 1, separatorBefore: true),
                "Other" => new([common], order: 3, separatorBefore: true),
                "First" => new([], order: -1, separatorBefore: true),
                "Pinned" => new([new("不应出现")]),
                _ => null,
            };
        }

        ForgeMorePopup.Populate(items, flyout, shell, PathFor);
        Assert.Equal(ForgeMorePopup.ResolveItems(shell.Manager.Layout), queried);
        Assert.Equal(["First", "Direct", "-", "分析"], Headers(items));
        var group = Assert.IsType<MenuItem>(items.Last());
        Assert.Equal(["曲线", "-", "Other"], Headers(group.Items));
        Assert.Equal(["A", "B", "C"], Headers(Assert.IsType<MenuItem>(group.Items[0]).Items));

        // 分类下只剩一项时仍保持原路径，不把叶项提升到前一层。
        foreach (var id in new[] { "A", "B", "C" }) shell.Open(id);
        ForgeMorePopup.Populate(items, flyout, shell, PathFor);
        Assert.Equal(["Other"], Headers(Assert.IsType<MenuItem>(items.Last()).Items));
        shell.Open("Other");
        ForgeMorePopup.Populate(items, flyout, shell, PathFor);
        Assert.Equal(["First", "Direct"], Headers(items));
        ForgeMorePopup.Populate(items, flyout, shell);
        Assert.Equal(["Direct", "First"], Headers(items));
    }

    [AvaloniaFact]
    public void Keys_are_local_to_each_parent_and_titles_are_not_path_expressions()
    {
        var shell = Hidden("A", "B", "C", "D");
        var items = new ObservableCollection<object>();
        ForgeMorePopup.Populate(items, new MenuFlyout(), shell, id => new([
            new("X/Y", key: id == "D" ? "main" : "Main"),
            new(id == "C" ? "另一个标题" : "共用", key: id == "B" ? "b" : "a")
        ]));

        Assert.Equal(["X/Y", "X/Y"], Headers(items));
        var first = Assert.IsType<MenuItem>(items[0]);
        Assert.Equal(["共用", "共用"], Headers(first.Items));
        Assert.Equal(["A", "C"], Headers(Assert.IsType<MenuItem>(first.Items[0]).Items));
        Assert.Equal(["B"], Headers(Assert.IsType<MenuItem>(first.Items[1]).Items));
        var second = Assert.IsType<MenuItem>(items[1]);
        Assert.Equal(["D"], Headers(Assert.IsType<MenuItem>(second.Items[0]).Items));
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(12)]
    [InlineData(64)]
    public void Every_level_is_preserved_and_old_leaf_icons_are_released(int depth)
    {
        var shell = Hidden("A");
        var vm = shell.Find("A")!;
        vm.Icon = new Border();
        vm.IconFactory = () => new Border();
        var path = new ForgeMoreMenuPath(Enumerable.Range(1, depth).Select(i => new ForgeMoreMenuGroup($"第{i}层")).ToArray());
        var items = new ObservableCollection<object>();
        var flyout = new MenuFlyout { ItemsSource = items };
        ForgeMorePopup.Populate(items, flyout, shell, _ => path);
        var item = Assert.Single(items.OfType<MenuItem>());
        foreach (var group in path.Groups)
        {
            Assert.Equal(group.Title, item.Header);
            item = Assert.Single(item.Items.OfType<MenuItem>());
        }
        Assert.Equal("A", item.Header);
        var icon = Assert.IsType<Border>(item.Icon);
        Assert.NotSame(vm.Icon, icon);

        ForgeMorePopup.Populate(items, flyout, shell);
        Assert.Null(item.Icon);
        Assert.NotSame(icon, Assert.Single(items.OfType<MenuItem>()).Icon);
    }

    /// <summary>在真实弹出层逐级展开，用鼠标或键盘选中实际叶项，验证激活并收起整棵菜单。</summary>
    [AvaloniaTheory]
    [InlineData(ForgeThemeFamily.ExpUi, false)]
    [InlineData(ForgeThemeFamily.Islands, false)]
    [InlineData(ForgeThemeFamily.ExpUi, true)]
    [InlineData(ForgeThemeFamily.Islands, true)]
    public void Deep_submenus_render_and_activate_only_the_selected_window(ForgeThemeFamily family, bool keyboard)
    {
        using var theme = ForgeThemeScope.Use(family);
        var shell = Hidden("Other");
        var created = 0;
        var vm = shell.Add("Target", "目标面板", ToolWindowAnchor.Left, () => { created++; return new Border(); });
        vm.IconFactory = () => new Border { Width = 16, Height = 16 };
        shell.Close(vm.Id, removeFromStripe: true);
        var frame = new ForgeControl { Shell = shell };
        var window = new Window { Width = 1280, Height = 600, Content = frame };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var button = Assert.Single(frame.GetVisualDescendants().OfType<ForgeMoreButton>(), x => x.IsAvailable);
            var flyout = Assert.IsType<MenuFlyout>(button.Flyout);
            var path = new ForgeMoreMenuPath([new("甲"), new("乙"), new("丙"), new("丁"), new("戊"), new("己")]);
            frame.MoreMenuPathSelector = id => id == vm.Id ? path : null;
            Click(button);
            Assert.True(flyout.IsOpen);
            var items = Assert.IsType<ObservableCollection<object>>(flyout.ItemsSource);
            var current = Assert.IsType<MenuItem>(items.Last());
            if (keyboard) Assert.True(current.Focus());
            foreach (var group in path.Groups)
            {
                Assert.Equal(group.Title, current.Header);
                Assert.True(current.Bounds.Width > 0);
                if (keyboard) Press(PhysicalKey.ArrowRight);
                else Click(current);
                Assert.True(current.IsSubMenuOpen);
                current = Assert.Single(current.Items.OfType<MenuItem>());
            }
            Assert.Equal(0, created);
            Assert.False(vm.IsShowStripeButton);
            Assert.Equal(vm.Title, current.Header);
            Assert.True(current.Bounds.Width > 0 && current.Bounds.Height > 0);
            Assert.IsType<Border>(current.Icon);
            if (keyboard) Press(PhysicalKey.Enter);
            else Click(current);
            Assert.False(flyout.IsOpen);
            Assert.Equal(vm.Id, shell.Manager.ActiveToolWindowId);
            Assert.True(vm.IsShowStripeButton);
            Assert.True(vm.IsOpen);
            Assert.Equal(1, created);
            Assert.Equal(["Other"], ForgeMorePopup.ResolveItems(shell.Manager.Layout));

            // 同一按钮下次打开时采用最新配置和标题，不缓存上次的分类和操作。
            shell.Close(vm.Id, removeFromStripe: true);
            vm.Title = "新名称";
            frame.MoreMenuPathSelector = null;
            Dispatcher.UIThread.RunJobs();
            Click(button);
            Assert.True(flyout.IsOpen);
            Assert.Equal(["Other", "新名称"], Headers(items));
            Assert.Equal(1, created);
        }
        finally { window.Close(); }

        void Press(PhysicalKey key)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }

        void Click(Control control)
        {
            var pos = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
            window.MouseMove(pos);
            window.MouseDown(pos, MouseButton.Left);
            window.MouseUp(pos, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Replacing_the_shell_closes_the_old_menu_and_rebinds_the_new_one()
    {
        var old = Hidden("Old");
        var frame = new ForgeControl { Shell = old, MoreMenuPathSelector = id => new([new(id + "组")]) };
        var window = new Window { Width = 700, Height = 450, Content = frame };
        try
        {
            window.Show();
            var oldMenu = OpenMenu();
            var next = Hidden("New");
            frame.Shell = next;
            Assert.False(oldMenu.IsOpen);
            var menu = OpenMenu();
            var group = Assert.Single(menu.ItemsSource!.OfType<MenuItem>());
            Assert.Equal("New组", group.Header);
            var leaf = Assert.Single(group.Items.OfType<MenuItem>());
            Assert.Equal("New", leaf.Header);
            leaf.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal("New", next.Manager.ActiveToolWindowId);
            Assert.Null(old.Manager.ActiveToolWindowId);
        }
        finally { window.Close(); }

        MenuFlyout OpenMenu()
        {
            Dispatcher.UIThread.RunJobs();
            var button = Assert.Single(frame.GetVisualDescendants().OfType<ForgeMoreButton>(), x => x.IsAvailable);
            var menu = Assert.IsType<MenuFlyout>(button.Flyout);
            menu.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            Assert.True(menu.IsOpen);
            return menu;
        }
    }

    private static ToolWindowShellViewModel Hidden(params string[] ids)
    {
        var shell = new ToolWindowShellViewModel();
        foreach (var id in ids)
        {
            shell.Add(id, id, ToolWindowAnchor.Left);
            shell.Close(id, removeFromStripe: true);
        }
        return shell;
    }

    private static string[] Headers(System.Collections.IEnumerable items) =>
        items.Cast<object>().Select(x => x is Separator ? "-" : (string)((MenuItem)x).Header!).ToArray();
}
