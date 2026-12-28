namespace Piccolo.Forge.Avalonia;

/// <summary>条带「更多」菜单路径中的一个分类。相同的分类可由多个工具窗口共享。</summary>
/// <remarks>键只在同一父分类内比较。标题用于显示，宿主可按当前语言提供。</remarks>
public sealed class ForgeMoreMenuGroup
{
    /// <summary>定义分类及其在同级菜单中的位置。</summary>
    /// <param name="title">非空的分类标题。</param>
    /// <param name="order">同级排序值，越小越靠前。</param>
    /// <param name="key">同级分类的稳定标识，省略时使用标题。用不同的键可区分同名分类。</param>
    /// <param name="separatorBefore">若该分类不是本层首项，在前面加分隔线。</param>
    public ForgeMoreMenuGroup(string title, int order = 0, string? key = null, bool separatorBefore = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (key is not null) ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Title = title;
        Key = key ?? title;
        Order = order;
        SeparatorBefore = separatorBefore;
    }

    /// <summary>分类显示名。</summary>
    public string Title { get; }

    /// <summary>同级分类键，按 StringComparison.Ordinal 区分大小写。</summary>
    public string Key { get; }

    /// <summary>与同级分类及工具窗口一起排序的值。</summary>
    public int Order { get; }

    /// <summary>是否在分类前分隔。</summary>
    public bool SeparatorBefore { get; }
}

/// <summary>工具窗口在条带「更多」菜单中的分类路径和末级位置，不参与布局持久化。</summary>
public sealed class ForgeMoreMenuPath
{
    /// <summary>按从外到内的顺序指定任意层数的分类，空路径表示直接列在根菜单。</summary>
    /// <param name="groups">分类序列。构造时保存快照，可在不同菜单打开周期复用。</param>
    /// <param name="order">工具窗口在所在层的排序值，越小越靠前。</param>
    /// <param name="separatorBefore">若该工具窗口不是本层首项，在前面加分隔线。</param>
    public ForgeMoreMenuPath(IReadOnlyList<ForgeMoreMenuGroup> groups, int order = 0, bool separatorBefore = false)
    {
        ArgumentNullException.ThrowIfNull(groups);
        var snapshot = groups.ToArray();
        foreach (var group in snapshot) ArgumentNullException.ThrowIfNull(group, nameof(groups));
        Groups = Array.AsReadOnly(snapshot);
        Order = order;
        SeparatorBefore = separatorBefore;
    }

    /// <summary>从根菜单到直接父分类的路径。</summary>
    public IReadOnlyList<ForgeMoreMenuGroup> Groups { get; }

    /// <summary>工具窗口在最后一层的排序值。</summary>
    public int Order { get; }

    /// <summary>是否在工具窗口前分隔。</summary>
    public bool SeparatorBefore { get; }
}
