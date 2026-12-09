namespace Piccolo.Forge.Mvvm;

/// <summary>可由编辑区通知布局可见性变化的文档内容。</summary>
/// <remarks>可见性按编辑区内展示同一内容的视口合并。它由布局决定，独立于窗口焦点及操作系统遮挡。</remarks>
public interface IEditorVisibilityAware
{
    /// <summary>文档在编辑区中开始或停止展示时调用。</summary>
    /// <param name="isVisible">至少有一个视口展示此内容时为 <see langword="true"/>。</param>
    void OnEditorVisibilityChanged(bool isVisible);
}
