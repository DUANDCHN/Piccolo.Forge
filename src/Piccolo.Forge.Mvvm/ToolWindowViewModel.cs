using System;
using Piccolo.Forge.Model;

namespace Piccolo.Forge.Mvvm;

/// <summary>
/// 一个工具窗口的可观察视图。
/// </summary>
/// <remarks>
/// 它是 <see cref="WindowInfo"/> 的**投影**，不是第二份真相：
/// 位置与可见性仍然由 <see cref="DesktopLayout"/> 说了算，这里只负责让 UI 能绑。
/// <para>
/// <see cref="Content"/> 是 <see cref="object"/> 而不是控件 ——
/// 宿主放 VM 进来，视图由宿主自己的 ViewLocator / DataTemplate 解析。
/// 控件库不认识宿主的视图。
/// </para>
/// </remarks>
public sealed class ToolWindowViewModel : ForgeObservableObject
{
    private string _title;
    private object? _icon;
    private bool _hasBadge;
    private object? _content;
    private bool _isOpen;
    private bool _isActive;
    private bool _isShowStripeButton = true;
    private ToolWindowAnchor _anchor;
    private bool _isSplit;
    private int _order = -1;

    /// <summary>建一个工具窗口的 VM。</summary>
    /// <param name="id">工具窗口 id，建好之后不变。</param>
    /// <param name="title">显示名。</param>
    public ToolWindowViewModel(string id, string? title = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        Id = id;
        _title = title ?? id;
    }

    /// <summary>工具窗口 id。</summary>
    public string Id { get; }

    /// <summary>显示名：条带按钮的提示、标题条上的标题。</summary>
    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    /// <summary>
    /// **再造一个**同样的图标，给条带按钮之外的地方用（「更多」菜单）。
    /// </summary>
    /// <remarks>
    /// <b>为什么不能直接复用 <see cref="Icon"/>。</b>宿主给的多半是个**控件实例**，
    /// 而一个 Avalonia 控件只能有一个父 —— 条带按钮和菜单项同时想挂它，后来的那个当场抛
    /// 「已经有父级」。2026-08-26 两个方向各踩了一次：先是菜单占着、条带按钮拿不回去，
    /// 再是条带按钮占着、菜单挂不上。
    /// <para>
    /// 所以第二处显示要的不是"同一个图标"，是"**一个一样的图标**"。宿主本来就有造它的代码
    /// （LDVision 的 <c>ShellHost.CreateIcon</c>），把那句给过来即可：
    /// <code>vm.IconFactory = () => CreateIcon(Symbol.Image);</code>
    /// </para>
    /// <para>
    /// 不给也能跑：那时「更多」菜单里那一项**不画图标**（宁可少个图标，也不能抛异常）。
    /// 图标是不可变的几何图形或字符时不受这条限制 —— 那种本来就能共享。
    /// </para>
    /// </remarks>
    public Func<object?>? IconFactory { get; set; }

    /// <summary>
    /// 条带按钮上的图标。
    /// </summary>
    /// <remarks>
    /// 同样是 <see cref="object"/>：宿主可以塞自己的图标控件、几何图形或字符。
    /// Forge 不带图标资源（原因见 <c>工具窗口模型.md</c> §17）。
    /// </remarks>
    public object? Icon
    {
        get => _icon;
        set => SetProperty(ref _icon, value);
    }

    /// <summary>
    /// 条带按钮上要不要亮一颗角标（图标右上角的小圆点）。
    /// </summary>
    /// <remarks>
    /// 语义由宿主定（典型：「我没看的时候有没有出事」—— 通知面板的未读警告 / 错误）。
    /// 库只负责画与即时刷新：改了立刻跟到按钮上，不等下一次同步。颜色走主题键 <c>Forge.*.StripeBadge</c>。
    /// </remarks>
    public bool HasBadge
    {
        get => _hasBadge;
        set => SetProperty(ref _hasBadge, value);
    }

    /// <summary>面板里放什么。宿主的 VM，视图由宿主解析。</summary>
    public object? Content
    {
        get
        {
            // 第一次真要用的时候才造 —— 见 ContentFactory
            if (_content is null && _contentFactory is { } factory)
            {
                _contentFactory = null;      // 只造一次，也防重入
                Content = factory();
            }

            return _content;
        }

        set
        {
            var previous = _content;
            if (ReferenceEquals(previous, value))
            {
                return;
            }

            // 内容可能是在面板打开后才由工厂创建的，给新实例补发当前状态。
            _content = value;
            if (IsOpen && previous is IToolWindowVisibilityAware previousAware)
            {
                previousAware.OnToolWindowVisibilityChanged(false);
            }

            NotifyContentVisibility();
            OnPropertyChanged(nameof(Content));
        }
    }

    private Func<object?>? _contentFactory;

    /// <summary>
    /// 内容的「第一次要用时才造」工厂。
    /// </summary>
    /// <remarks>
    /// 登记与造实例是两件事：条带按钮从启动就该全都在，而重面板（相机画面、图表、日志）
    /// 不该为了一个按钮就先造出来。给了工厂之后，第一次读 <see cref="Content"/> 才调用它。
    /// <para>
    /// <b>为什么要有这个东西</b>：不给工厂的话，宿主得自己找一个时机去创建 ——
    /// 而「用户点条带按钮」这条路走的是库内部的开合，宿主根本插不上手，
    /// 结果就是按钮点了、面板开了、里面是空的。这个坑踩过一次。
    /// </para>
    /// <para>只调一次；调用前会先清掉自身，所以工厂里再读 <see cref="Content"/> 不会无限递归。</para>
    /// </remarks>
    public Func<object?>? ContentFactory
    {
        get => _contentFactory;
        set => _contentFactory = value;
    }

    /// <summary>内容是不是已经造出来了（不会触发 <see cref="ContentFactory"/>）。</summary>
    public bool IsContentCreated => _content is not null;

    /// <summary>现在是不是可见（对应 <see cref="WindowInfo.IsVisible"/>）。</summary>
    public bool IsOpen
    {
        get => _isOpen;
        internal set
        {
            if (_isOpen == value)
            {
                return;
            }

            // 先通知现有实例。属性订阅者随后读取 Content 时可能才创建新实例，
            // 新实例由 Content setter 接收一次当前状态。
            _isOpen = value;
            NotifyContentVisibility();
            OnPropertyChanged(nameof(IsOpen));
            VisibilityChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>工具窗口在 Forge 布局中展示或隐藏时触发，结果可从 <see cref="IsOpen"/> 读取。</summary>
    public event EventHandler? VisibilityChanged;

    /// <summary>同步已创建内容的状态，隐藏面板的可见性更新不得触发按需工厂。</summary>
    private void NotifyContentVisibility()
    {
        if (_content is IToolWindowVisibilityAware aware)
        {
            aware.OnToolWindowVisibilityChanged(IsOpen);
        }
    }

    /// <summary>是不是当前活跃的那个（决定条带按钮与标题条的高亮）。</summary>
    public bool IsActive
    {
        get => _isActive;
        internal set => SetProperty(ref _isActive, value);
    }

    /// <summary>条带上要不要有它的按钮（对应 <see cref="WindowInfo.IsShowStripeButton"/>）。</summary>
    public bool IsShowStripeButton
    {
        get => _isShowStripeButton;
        internal set => SetProperty(ref _isShowStripeButton, value);
    }

    /// <summary>停靠边。</summary>
    public ToolWindowAnchor Anchor
    {
        get => _anchor;
        internal set
        {
            if (SetProperty(ref _anchor, value))
            {
                OnPropertyChanged(nameof(Placement));
            }
        }
    }

    /// <summary>是不是同一条边的另一半。</summary>
    public bool IsSplit
    {
        get => _isSplit;
        internal set
        {
            if (SetProperty(ref _isSplit, value))
            {
                OnPropertyChanged(nameof(Placement));
            }
        }
    }

    /// <summary>条带内的次序。</summary>
    public int Order
    {
        get => _order;
        internal set => SetProperty(ref _order, value);
    }

    /// <summary>
    /// 按钮该画在哪根条带的哪一组 —— 派生量，不持久化。
    /// </summary>
    /// <remarks>见 <see cref="StripePlacementResolver.Resolve"/>。</remarks>
    public StripePlacement Placement => StripePlacementResolver.Resolve(Anchor, IsSplit);

    /// <summary>这个工具窗口里的那几块内容。</summary>
    public ToolWindowContentManager Contents { get; } = new();

    /// <summary>从模型状态同步一次。</summary>
    /// <param name="info">模型里的状态。</param>
    /// <param name="isActive">是不是当前活跃的那个。</param>
    internal void SyncFrom(WindowInfo info, bool isActive)
    {
        ArgumentNullException.ThrowIfNull(info);

        IsOpen = info.IsVisible;
        IsShowStripeButton = info.IsShowStripeButton;
        Anchor = info.Anchor;
        IsSplit = info.IsSplit;
        Order = info.Order;
        IsActive = isActive;
    }
}
