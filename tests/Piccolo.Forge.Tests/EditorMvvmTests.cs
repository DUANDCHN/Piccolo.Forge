using Piccolo.Forge.Model;
using Piccolo.Forge.Mvvm;
using Piccolo.Forge.Mvvm.Controls;
using Xunit;

namespace Piccolo.Forge.Tests;

/// 编辑区的可观察层。
public class EditorMvvmTests
{
    private sealed class ImageDoc(string id) : EditorPanel(id);

    private sealed class VisibleDoc(string id) : EditorPanel(id), IEditorVisibilityAware
    {
        public List<bool> Changes { get; } = [];

        public void OnEditorVisibilityChanged(bool isVisible) => Changes.Add(isVisible);
    }

    [Fact]
    public void Visibility_follows_displayed_tabs_even_when_focus_does_not_change()
    {
        var editor = new EditorAreaViewModel();
        var left = new VisibleDoc("left");
        var right = new VisibleDoc("right");
        var transitions = new List<(string Id, bool Visible)>();
        editor.DocumentVisibilityChanged += (_, tab) => transitions.Add((tab.Id, tab.IsVisibleInLayout));
        var leftTab = editor.Open(left);
        var rightTab = editor.Open(right);
        Assert.False(leftTab.IsVisibleInLayout);

        // 拖走当前页，左侧露出，右侧焦点仍处于同一张文档。
        Assert.True(editor.DropTab(rightTab.Id, editor.Area.CurrentGroup, EditorDropSide.Right));
        Assert.Same(rightTab, editor.ActiveTab);
        Assert.True(leftTab.IsVisibleInLayout);
        Assert.True(rightTab.IsVisibleInLayout);

        editor.Select(leftTab.Id);
        var rightGroup = editor.Groups[1].Group;
        Assert.True(editor.Area.MaximizeOrNormalize(rightGroup));
        Assert.False(editor.Area.MaximizeOrNormalize(rightGroup));
        Assert.Equal([true, false, true], left.Changes);
        Assert.Equal([true], right.Changes);
        Assert.Equal([("left", true), ("left", false), ("right", true), ("left", true)], transitions);
    }

    [Fact]
    public void A_shared_split_document_hides_only_after_its_last_viewport_is_closed()
    {
        var editor = new EditorAreaViewModel();
        var content = new VisibleDoc("shared");
        var tab = editor.Open(content);
        editor.Area.Split(editor.Area.CurrentGroup, isVertical: false);
        Assert.All(editor.Groups, group => Assert.Same(tab, group.Selected));

        // 关闭第一份仍保留文档身份与可见状态，宿主也不会提前释放其内容。
        var closed = new List<EditorTabViewModel>();
        editor.TabClosed += (_, closedTab) => closed.Add(closedTab);
        Assert.True(editor.Close(tab.Id));
        Assert.Same(tab, editor.Find(tab.Id));
        Assert.True(tab.IsVisibleInLayout);
        Assert.Empty(closed);
        Assert.Equal([true], content.Changes);

        Assert.True(editor.Close(tab.Id));
        Assert.False(tab.IsVisibleInLayout);
        Assert.Equal([tab], closed);
        Assert.Equal([true, false], content.Changes);
    }

    [Fact]
    public void Replacing_content_notifies_both_documents_without_changing_tab_visibility()
    {
        var editor = new EditorAreaViewModel();
        var previous = new VisibleDoc("doc");
        var replacement = new VisibleDoc("doc");
        var tab = editor.Open(previous);
        tab.Content = replacement;

        Assert.True(tab.IsVisibleInLayout);
        Assert.Equal([true, false], previous.Changes);
        Assert.Equal([true], replacement.Changes);
    }

    [Fact]
    public void Opening_a_panel_takes_its_identity_from_the_panel()
    {
        var editor = new EditorAreaViewModel();
        var doc = new ImageDoc("cam-1") { Title = "相机 1", Icon = "C" };

        var tab = editor.Open(doc);

        Assert.Equal("cam-1", tab.Id);
        Assert.Equal("相机 1", tab.Title);
        Assert.Equal("C", tab.Icon);
        Assert.Same(doc, tab.Content);
    }

    [Fact]
    public void The_first_tab_is_selected()
    {
        var editor = new EditorAreaViewModel();
        var tab = editor.Open("a", "A");

        Assert.True(tab.IsSelected);
        Assert.Same(tab, editor.Groups[0].Selected);
    }

    [Fact]
    public void Selecting_flips_IsSelected_on_both()
    {
        var editor = new EditorAreaViewModel();
        var a = editor.Open("a", "A");
        var b = editor.Open("b", "B");

        editor.Select("a");

        Assert.True(a.IsSelected);
        Assert.False(b.IsSelected);
    }

    [Fact]
    public void Closing_a_tab_does_not_rebuild_the_others()
    {
        // 与工具窗口那边同一条规矩：宿主塞的内容不能被重造
        var editor = new EditorAreaViewModel();
        var a = editor.Open("a", "A");
        var live = new object();
        a.Content = live;
        editor.Open("b", "B");

        editor.Close("b");

        Assert.Same(a, editor.Find("a"));
        Assert.Same(live, a.Content);
    }

    [Fact]
    public void Splitting_shows_up_as_two_groups()
    {
        var editor = new EditorAreaViewModel();
        editor.Open("a", "A");
        editor.Open("b", "B");

        editor.Area.Split(editor.Area.CurrentGroup, isVertical: false);

        Assert.Equal(2, editor.Groups.Count);
        Assert.True(editor.Groups[1].IsCurrent);
        Assert.False(editor.Groups[0].IsCurrent);
    }

    [Fact]
    public void The_same_tab_vm_is_reused_across_groups()
    {
        // 分屏把选中那个带过去；VM 是同一个，内容不重造
        var editor = new EditorAreaViewModel();
        var a = editor.Open("a", "A");
        a.Content = new object();
        var content = a.Content;

        editor.Area.Split(editor.Area.CurrentGroup, isVertical: true);

        Assert.Same(a, editor.Find("a"));
        Assert.Same(content, a.Content);
    }

    [Fact]
    public void Unsplitting_collapses_the_groups_back()
    {
        var editor = new EditorAreaViewModel();
        editor.Open("a", "A");
        var left = editor.Area.CurrentGroup;
        editor.Area.Split(left, isVertical: false);
        Assert.Equal(2, editor.Groups.Count);

        editor.Area.Unsplit(left);

        Assert.Single(editor.Groups);
    }

    [Fact]
    public void Pin_state_reaches_the_view_model()
    {
        var editor = new EditorAreaViewModel();
        var tab = editor.Open("a", "A");
        Assert.False(tab.IsPinned);

        // 走编辑区这一层，才有变更通知
        Assert.True(editor.Area.SetPinned("a", pinned: true));

        Assert.True(tab.IsPinned);
    }

    [Fact]
    public void Restoring_puts_the_tree_back_and_lets_the_host_reclaim_content()
    {
        var saved = new EditorAreaViewModel();
        saved.Open(new ImageDoc("cam-1") { Title = "相机 1" });
        saved.Open(new ImageDoc("cam-2") { Title = "相机 2" });
        saved.Area.SetPinned("cam-1", true);
        saved.Area.Split(saved.Area.CurrentGroup, isVertical: false);
        var xml = EditorLayoutSerializer.Write(saved.Area);

        var restored = new EditorAreaViewModel();
        var dropped = restored.Restore(xml, id => new ImageDoc(id) { Title = id });

        Assert.Empty(dropped);
        Assert.Equal(2, restored.Groups.Count);
        var tab = restored.Find("cam-1");
        Assert.NotNull(tab);
        Assert.True(tab!.IsPinned);
        Assert.IsType<ImageDoc>(tab.Content);
    }

    [Fact]
    public void A_tab_the_host_no_longer_recognises_is_dropped()
    {
        // 上游 EditorsSplitters.kt:1748-1768 resolveFileOrLogError：
        // 解析不到文件就记 warn 然后返回 null，那一页不再恢复。
        var saved = new EditorAreaViewModel();
        saved.Open(new ImageDoc("still-here"));
        saved.Open(new ImageDoc("deleted"));
        var xml = EditorLayoutSerializer.Write(saved.Area);

        var restored = new EditorAreaViewModel();
        var dropped = restored.Restore(xml, id => id == "deleted" ? null : new ImageDoc(id));

        Assert.Equal(["deleted"], dropped);
        Assert.Null(restored.Find("deleted"));
        Assert.NotNull(restored.Find("still-here"));
        Assert.Single(restored.Groups[0].Tabs);
    }

    [Fact]
    public void Restoring_without_a_factory_keeps_every_tab_with_empty_content()
    {
        var saved = new EditorAreaViewModel();
        saved.Open(new ImageDoc("cam-1"));
        var xml = EditorLayoutSerializer.Write(saved.Area);

        var restored = new EditorAreaViewModel();
        Assert.Empty(restored.Restore(xml));

        Assert.Single(restored.Groups[0].Tabs);
        Assert.Null(restored.Groups[0].Tabs[0].Content);
    }

    [Fact]
    public void Closing_a_tab_tells_the_host_so_it_can_release_the_content()
    {
        // 上游 EditorWindow.kt:759 在关闭的 finally 里广播 fileClosed，
        // 宿主靠它释放资源（相机会话、图像帧）。
        var editor = new EditorAreaViewModel();
        var doc = new ImageDoc("cam-1");
        editor.Open(doc);

        EditorTabViewModel? closed = null;
        editor.TabClosed += (_, tab) => closed = tab;

        editor.Close("cam-1");

        Assert.NotNull(closed);
        Assert.Equal("cam-1", closed!.Id);
        Assert.Same(doc, closed.Content);
    }

    [Fact]
    public void A_closed_tab_is_no_longer_held_by_the_area()
    {
        var editor = new EditorAreaViewModel();
        editor.Open(new ImageDoc("cam-1"));
        editor.Close("cam-1");

        Assert.Null(editor.Find("cam-1"));

        // 再开同一个 id 是一张全新的页，不该复活旧的那张
        var doc = new ImageDoc("cam-1");
        var reopened = editor.Open(doc);
        Assert.Same(doc, reopened.Content);
    }

    [Fact]
    public void Closing_a_tab_that_is_not_there_tells_nobody()
    {
        var editor = new EditorAreaViewModel();
        editor.Open(new ImageDoc("cam-1"));

        var count = 0;
        editor.TabClosed += (_, _) => count++;

        Assert.False(editor.Close("nope"));
        Assert.Equal(0, count);
    }

    [Fact]
    public void The_active_tab_is_the_selected_one_in_the_current_group()
    {
        var editor = new EditorAreaViewModel();
        var seen = new List<string?>();
        editor.ActiveTabChanged += (_, tab) => seen.Add(tab?.Id);

        editor.Open(new ImageDoc("cam-1"));
        editor.Open(new ImageDoc("cam-2"));
        editor.Select("cam-1");

        Assert.Equal("cam-1", editor.ActiveTab?.Id);
        Assert.Equal(["cam-1", "cam-2", "cam-1"], seen);
    }

    [Fact]
    public void Closing_the_last_tab_reports_no_active_tab()
    {
        var editor = new EditorAreaViewModel();
        editor.Open(new ImageDoc("cam-1"));

        EditorTabViewModel? last = null;
        var reported = false;
        editor.ActiveTabChanged += (_, tab) => { last = tab; reported = true; };

        editor.Close("cam-1");

        Assert.True(reported);
        Assert.Null(last);
        Assert.Null(editor.ActiveTab);
    }

    [Fact]
    public void Double_clicking_a_preview_tab_only_promotes_it()
    {
        // EditorTabbedContainer.kt:341-347：是预览页就转正，**到此为止**，不最大化。
        var editor = new EditorAreaViewModel();
        editor.Open(new ImageDoc("a"));
        editor.Area.Split(editor.Area.CurrentGroup, isVertical: false);
        var split = (EditorSplit)editor.Area.Root;

        editor.Open("preview", "预览", isPreview: true);
        Assert.True(editor.DoubleClick("preview"));

        Assert.False(editor.Find("preview")!.IsPreview);
        Assert.Equal(EditorSplit.DefaultProportion, split.Proportion);
    }

    [Fact]
    public void Double_clicking_a_normal_tab_maximizes_then_normalizes()
    {
        var editor = new EditorAreaViewModel();
        editor.Open(new ImageDoc("a"));
        editor.Area.Split(editor.Area.CurrentGroup, isVertical: false);
        var split = (EditorSplit)editor.Area.Root;

        Assert.True(editor.DoubleClick("a"));
        Assert.Equal(EditorSplit.MaxProportion, split.Proportion);

        Assert.True(editor.DoubleClick("a"));
        Assert.Equal(EditorSplit.DefaultProportion, split.Proportion);
    }

    [Fact]
    public void Double_clicking_a_tab_that_is_not_there_does_nothing()
    {
        var editor = new EditorAreaViewModel();
        Assert.False(editor.DoubleClick("nope"));
    }
}
