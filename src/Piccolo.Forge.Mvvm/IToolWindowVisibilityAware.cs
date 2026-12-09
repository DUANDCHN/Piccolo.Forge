namespace Piccolo.Forge.Mvvm;

/// <summary>可由 Forge 通知布局可见性的工具窗口内容。</summary>
/// <remarks>初次挂入时收到当前状态，之后仅在显隐变化时收到通知。布局状态独立于窗口焦点。</remarks>
public interface IToolWindowVisibilityAware
{
    /// <summary>工具窗口的内容在 Forge 布局中展示或隐藏时调用。</summary>
    /// <param name="isVisible">停靠区或浮动窗口中展示该内容时为 <see langword="true"/>。</param>
    void OnToolWindowVisibilityChanged(bool isVisible);
}
