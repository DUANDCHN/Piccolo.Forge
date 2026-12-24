using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Xml.Linq;
using Piccolo.Forge.Model;

namespace Piccolo.Forge.Mvvm;

/// <summary>
/// 整个工具窗口外壳的 VM：宿主接的就是这个。
/// </summary>
/// <remarks>
/// 它把 <see cref="ToolWindowManager"/> 的状态投影成可绑定的集合。
/// <para>
/// **投影是单向的**：位置与可见性的真相在模型层，这里只跟着变。
/// 想改就调 <see cref="Open"/> / <see cref="Close"/> / <see cref="MoveTo"/>，
/// 它们最终都落到 <see cref="Manager"/> 上。
/// </para>
/// </remarks>
public sealed class ToolWindowShellViewModel : ForgeObservableObject
{
    private readonly Dictionary<string, ToolWindowViewModel> _byId = new(StringComparer.Ordinal);
    private readonly ObservableCollection<ToolWindowViewModel> _toolWindows = [];
    private readonly Dictionary<(StripeSide Side, StripeGroup Group), ObservableCollection<ToolWindowViewModel>> _groups = [];

    // 只读包装会订阅源集合的两个事件，按组与源集合共用生命周期，避免刷新条带时积累订阅。
    private readonly Dictionary<(StripeSide Side, StripeGroup Group), ReadOnlyObservableCollection<ToolWindowViewModel>> _groupViews = [];

    private bool _showToolWindowNames;

    /// <summary>用一个管理器建外壳 VM。</summary>
    /// <param name="manager">工具窗口管理器；不给就按新 UI 的默认布局建一个空的。</param>
    public ToolWindowShellViewModel(ToolWindowManager? manager = null)
    {
        Manager = manager ?? new ToolWindowManager(new DesktopLayout());
        Manager.StateChanged += (_, _) => Sync();

        foreach (var side in new[] { StripeSide.Left, StripeSide.Right })
        {
            foreach (var group in new[] { StripeGroup.Top, StripeGroup.Bottom })
            {
                var items = new ObservableCollection<ToolWindowViewModel>();
                _groups[(side, group)] = items;
                _groupViews[(side, group)] = new(items);
            }
        }

        ToolWindows = new ReadOnlyObservableCollection<ToolWindowViewModel>(_toolWindows);

        foreach (var info in Manager.Layout.GetSortedList())
        {
            Track(new ToolWindowViewModel(info.Id, info.Id));
        }

        Sync();
    }

    /// <summary>底下那个管理器。</summary>
    public ToolWindowManager Manager { get; }

    /// <summary>所有工具窗口。</summary>
    public ReadOnlyObservableCollection<ToolWindowViewModel> ToolWindows { get; }

    /// <summary>条带上是否在图标下面显示名字。</summary>
    /// <remarks>
    /// <b>这里是运行期的真相</b>，控件（<c>ForgeControl.ShowToolWindowNames</c>）跟着它走：
    /// 菜单里切换会落到这里，宿主也从这里读写。
    /// <para>
    /// <b>库不负责持久化它。</b>上游把它放在应用级的 <c>UISettings.showToolWindowsNames</c>
    /// （<c>UISettings.kt:40-45</c> 存 <c>ui.lnf.xml</c>，跨项目全局），而**布局**是项目级的
    /// （<c>ToolWindowManagerState.kt:38</c> 存 <c>workspace.xml</c>）—— 两条线，不是一回事。
    /// 宿主想存哪就存哪，订阅 <see cref="ForgeObservableObject.PropertyChanged"/> 即可。
    /// </para>
    /// </remarks>
    public bool ShowToolWindowNames
    {
        get => _showToolWindowNames;
        set => SetProperty(ref _showToolWindowNames, value);
    }

    /// <summary>某个工具窗口的状态变了（开合、位置、活跃）。</summary>
    public event EventHandler<ToolWindowStateChangedEventArgs>? StateChanged
    {
        add => Manager.StateChanged += value;
        remove => Manager.StateChanged -= value;
    }

    /// <summary>
    /// 登记一个工具窗口。
    /// </summary>
    /// <remarks>
    /// 位置用 <c>(anchor, isSplit)</c> 表达 —— **不是「四个角」**。
    /// 两者的区别是整个 Forge 项目的起点，见 <c>工具窗口模型.md</c> §1。
    /// </remarks>
    /// <param name="id">工具窗口 id。</param>
    /// <param name="title">显示名。</param>
    /// <param name="anchor">停靠边。</param>
    /// <param name="isSplit">是不是同一条边的另一半。</param>
    /// <param name="icon">条带按钮上的图标。</param>
    /// <returns>建好的 VM。</returns>
    public ToolWindowViewModel Add(
        string id,
        string title,
        ToolWindowAnchor anchor,
        bool isSplit = false,
        object? icon = null)
    {
        return AddCore(id, title, anchor, isSplit, icon, panel: null);
    }

    /// <summary>
    /// 登记一个工具窗口，内容<b>第一次要用时才造</b>。
    /// </summary>
    /// <remarks>
    /// 按需面板走这个：按钮从启动就在，实例等到真被打开才创建
    /// （<see cref="ToolWindowViewModel.ContentFactory"/>）。
    /// <para>
    /// 别自己去找「该创建了」的时机 —— 用户点条带按钮走的是库内部的开合，
    /// 宿主插不上手；那条路上漏掉创建，表现就是「按钮点了、面板开了、里面是空的」。
    /// </para>
    /// </remarks>
    /// <param name="id">工具窗口 id。</param>
    /// <param name="title">显示名。</param>
    /// <param name="anchor">停靠边。</param>
    /// <param name="contentFactory">第一次要用内容时调用一次。</param>
    /// <param name="isSplit">是不是同一条边的另一半。</param>
    /// <param name="icon">条带按钮上的图标。</param>
    /// <returns>建好的 VM。</returns>
    public ToolWindowViewModel Add(
        string id,
        string title,
        ToolWindowAnchor anchor,
        Func<object?> contentFactory,
        bool isSplit = false,
        object? icon = null)
    {
        ArgumentNullException.ThrowIfNull(contentFactory);

        var vm = AddCore(id, title, anchor, isSplit, icon, panel: null);
        vm.ContentFactory = contentFactory;
        return vm;
    }

    /// <summary>
    /// 登记一块工具面板 —— **身份从面板自己来**。
    /// </summary>
    /// <remarks>
    /// 这是推荐的登记方式：面板继承 <c>ToolWindowPanel</c> 之后自带
    /// <see cref="IForgePanel.Id"/> / <see cref="IForgePanel.Title"/> / <see cref="IForgePanel.Icon"/>，
    /// 宿主不必再把同样的东西说第二遍。
    /// <para>
    /// 面板的 <c>Title</c> / <c>Icon</c> 改了会**自动跟到**条带按钮与标题条上
    /// （面板实现了 <see cref="INotifyPropertyChanged"/> 时）—— 切语言只改一处。
    /// </para>
    /// <para>
    /// 参数里只剩「停哪条边、哪一半」：**按钮画在哪根条带是算出来的**，
    /// 见 <see cref="StripePlacementResolver.Resolve"/>。
    /// </para>
    /// </remarks>
    /// <param name="panel">面板本身，同时是内容。</param>
    /// <param name="anchor">停靠边。</param>
    /// <param name="isSplit">是不是同一条边的另一半。</param>
    /// <returns>建好的 VM。</returns>
    public ToolWindowViewModel Add(IToolWindowPanel panel, ToolWindowAnchor anchor, bool isSplit = false)
    {
        ArgumentNullException.ThrowIfNull(panel);
        return AddCore(panel.Id, panel.Title, anchor, isSplit, panel.Icon, panel);
    }

    private ToolWindowViewModel AddCore(
        string id,
        string title,
        ToolWindowAnchor anchor,
        bool isSplit,
        object? icon,
        IForgePanel? panel)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        var order = Manager.Layout.GetNextOrder(WindowInfo.DefaultPaneId, anchor);
        Manager.Layout.SetInfo(new WindowInfo
        {
            Id = id,
            Anchor = anchor,
            IsSplit = isSplit,
            Order = order,
        });

        var vm = new ToolWindowViewModel(id, title) { Icon = icon };

        if (panel is not null)
        {
            vm.Content = panel;

            // 面板的 Title / Icon 改了自动跟过来，宿主不用手工同步两份
            if (panel is INotifyPropertyChanged observable)
            {
                observable.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName is null or nameof(IForgePanel.Title))
                    {
                        vm.Title = panel.Title;
                    }

                    if (e.PropertyName is null or nameof(IForgePanel.Icon))
                    {
                        vm.Icon = panel.Icon;
                    }
                };
            }
        }

        Track(vm);
        Sync();
        return vm;
    }

    /// <summary>按 id 找，没有就 <see langword="null"/>。</summary>
    /// <param name="id">工具窗口 id。</param>
    /// <returns>VM。</returns>
    public ToolWindowViewModel? Find(string id) => _byId.GetValueOrDefault(id);

    /// <summary>
    /// 某根条带某一组里该显示哪些按钮。
    /// </summary>
    /// <remarks>
    /// 集合是活的：位置一变，元素自己在组之间挪，UI 只要绑一次。
    /// 次序按 <see cref="StripePlacementResolver.CreateButtonLayoutComparer"/>。
    /// </remarks>
    /// <param name="side">哪根条带。</param>
    /// <param name="group">哪一组。</param>
    /// <returns>该组的工具窗口。</returns>
    public ReadOnlyObservableCollection<ToolWindowViewModel> GetGroup(StripeSide side, StripeGroup group)
        => _groupViews[(side, group)];

    /// <summary>打开（并激活）一个工具窗口。</summary>
    /// <param name="id">工具窗口 id。</param>
    public void Open(string id) => Manager.Activate(id);

    /// <summary>关掉一个工具窗口。</summary>
    /// <param name="id">工具窗口 id。</param>
    /// <param name="removeFromStripe">是否连条带按钮一起摘掉。</param>
    public void Close(string id, bool removeFromStripe = false)
        => Manager.Hide(id, hideSide: false, removeFromStripe: removeFromStripe);

    /// <summary>把一个工具窗口挪到别处。</summary>
    /// <param name="id">工具窗口 id。</param>
    /// <param name="anchor">目标边。</param>
    /// <param name="isSplit">目标是哪一半。</param>
    public void MoveTo(string id, ToolWindowAnchor anchor, bool isSplit)
        => Manager.MoveTo(id, anchor, order: -1, isSplit: isSplit);

    /// <summary>
    /// 某条边上现在显示的是哪个。
    /// </summary>
    /// <remarks>「一格一个可见窗口」，所以同一 <c>(anchor, isSplit)</c> 最多一个。</remarks>
    /// <param name="anchor">停靠边。</param>
    /// <param name="isSplit">哪一半。</param>
    /// <returns>正在显示的那个；没有则 <see langword="null"/>。</returns>
    public ToolWindowViewModel? OpenOn(ToolWindowAnchor anchor, bool isSplit = false)
        => _toolWindows.FirstOrDefault(x => x.IsOpen && x.Anchor == anchor && x.IsSplit == isSplit);

    /// <summary>
    /// 从存档里恢复工具窗口的摆放。
    /// </summary>
    /// <remarks>
    /// 存档里只有摆放（在哪条边、多宽、开没开、什么形态），
    /// **没有内容和图标** —— 那些是宿主在 <c>Add</c> 时给的，所以恢复必须在**登记完之后**做：
    /// 存档里认不出来的 id 直接忽略，登记了但存档里没有的保持默认摆放。
    /// </remarks>
    /// <param name="xml">存档根元素（<see cref="ToolWindowLayoutSerializer"/> 写出来的）。</param>
    /// <returns>真正套上去的工具窗口 id。</returns>
    public IReadOnlyList<string> RestoreLayout(XElement xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        var layout = ToolWindowLayoutSerializer.Read(xml);
        var applied = Manager.SetLayout(layout);
        RestoreContentOrder(layout);
        return applied;
    }

    /// <summary>把当前摆放写成存档。</summary>
    /// <remarks>
    /// 写之前先把各面板**标题条上那排内容 tab 的顺序**抓进模型：那排 tab 住在 VM 上
    /// （宿主登记时给的），模型自己不知道用户把它们拖成了什么次序。
    /// </remarks>
    /// <returns>存档根元素。</returns>
    public XElement SaveLayout()
    {
        CaptureContentOrder();
        return ToolWindowLayoutSerializer.Write(Manager.Layout);
    }

    /// <summary>把每块面板当前的内容 tab 顺序写回模型（存盘前调）。</summary>
    private void CaptureContentOrder()
    {
        foreach (var vm in _toolWindows)
        {
            if (Manager.Layout.GetInfo(vm.Id) is not { } info)
            {
                continue;
            }

            var order = vm.Contents.Contents.Select(c => c.Id).ToArray();

            // 没有内容 tab 的面板（绝大多数）不去动模型 —— 免得每次存盘都造一份新的 WindowInfo。
            if (order.Length == 0 && info.ContentOrder.Count == 0)
            {
                continue;
            }

            Manager.Layout.SetInfo(info with { ContentOrder = order });
        }
    }

    /// <summary>
    /// 按存档里的顺序把各面板的内容 tab 重排（恢复布局时调）。
    /// </summary>
    /// <remarks>
    /// 存档里只有**顺序**，内容本身仍由宿主登记（见 <see cref="RestoreLayout"/> 的说明）。
    /// 于是两边可能对不齐，两个方向都得容错：
    /// <list type="bullet">
    /// <item>存档里有、现在没有的 id：跳过（宿主换版本删了一块）。</item>
    /// <item>现在有、存档里没有的：留在原地（新增的一块，排在它自然的位置上）。</item>
    /// </list>
    /// 逐个把该在前面的挪到前面，用的是内容管理器自己的 <c>Reorder</c>（与拖拽同一条路径）。
    /// </remarks>
    /// <param name="layout">刚读出来的布局。</param>
    private void RestoreContentOrder(DesktopLayout layout)
    {
        foreach (var vm in _toolWindows)
        {
            if (layout.GetInfo(vm.Id) is not { ContentOrder.Count: > 0 } info)
            {
                continue;
            }

            // 按存档顺序，把每一块依次挪到"当前该在的位置"上：
            // 走一遍之后，存档里出现过的那些就按存档排好了，其余的保持相对次序。
            var target = 0;
            foreach (var id in info.ContentOrder)
            {
                var contents = vm.Contents.Contents;
                var from = -1;
                for (var i = 0; i < contents.Count; i++)
                {
                    if (string.Equals(contents[i].Id, id, StringComparison.Ordinal))
                    {
                        from = i;
                        break;
                    }
                }

                if (from < 0)
                {
                    continue;   // 存档里有、现在没登记这一块
                }

                if (from != target && target < contents.Count)
                {
                    vm.Contents.Reorder(id, contents[target].Id);
                }

                target++;
            }
        }
    }

    private void Track(ToolWindowViewModel vm)
    {
        _byId[vm.Id] = vm;
        _toolWindows.Add(vm);
    }

    /// <summary>
    /// 把模型的状态刷进 VM。
    /// </summary>
    /// <remarks>
    /// **只改属性和集合成员，不重建任何 VM** —— 这是这一层存在的理由：
    /// 宿主塞进 <see cref="ToolWindowViewModel.Content"/> 的东西
    /// （相机实时画面、图表、日志）不能因为开关了别的面板就被重造一遍。
    /// </remarks>
    private void Sync()
    {
        // 用「此刻焦点在哪个」而不是「最后活跃过哪个」：后者只增不减，
        // 焦点回到图像区之后条带按钮仍会亮着（见 ToolWindowManager.ActiveToolWindowId）。
        var active = Manager.ActiveToolWindowId;

        foreach (var vm in _toolWindows)
        {
            if (Manager.Layout.GetInfo(vm.Id) is { } info)
            {
                vm.SyncFrom(info, isActive: string.Equals(active, vm.Id, StringComparison.Ordinal) && info.IsVisible);
            }
        }

        SyncGroups();
    }

    private void SyncGroups()
    {
        foreach (var ((side, group), target) in _groups)
        {
            var anchor = group == StripeGroup.Bottom
                ? ToolWindowAnchor.Bottom
                : side == StripeSide.Left ? ToolWindowAnchor.Left : ToolWindowAnchor.Right;

            var wanted = _toolWindows
                .Where(x => (x.IsShowStripeButton || x.IsOpen) && x.Anchor != ToolWindowAnchor.Top)
                .Where(x => x.Placement == new StripePlacement(side, group))
                .Select(x => (Vm: x, Info: Manager.Layout.GetInfo(x.Id)!))
                .OrderBy(x => x.Info, StripePlacementResolver.CreateButtonLayoutComparer(anchor))
                .Select(x => x.Vm)
                .ToList();

            Reconcile(target, wanted);
        }
    }

    /// <summary>
    /// 把目标集合调成想要的样子，**只动有差异的位置**。
    /// </summary>
    /// <remarks>整个清空再填会让绑定到它的控件全部重建，正是要避免的。</remarks>
    private static void Reconcile(
        ObservableCollection<ToolWindowViewModel> target,
        IReadOnlyList<ToolWindowViewModel> wanted)
    {
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            var item = wanted[i];
            var current = target.IndexOf(item);

            if (current < 0)
            {
                target.Insert(i, item);
            }
            else if (current != i)
            {
                target.Move(current, i);
            }
        }
    }
}
