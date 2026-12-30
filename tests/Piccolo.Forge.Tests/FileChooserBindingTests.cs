using System.Linq;
using Avalonia.Controls;
using Avalonia.Dialogs;
using Avalonia.Dialogs.Internal;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Piccolo.Forge.Avalonia;
using Piccolo.Forge.Themes;
using Xunit;

namespace Piccolo.Forge.Tests;

public class FileChooserBindingTests
{
    // 直接使用 Avalonia 的对话框模型，覆盖模板及两个集合的独立数据上下文。
    [AvaloniaTheory]
    [InlineData(ForgeThemeFamily.ExpUi)]
    [InlineData(ForgeThemeFamily.Islands)]
    public void 文件选择器能显示并回写当前模型(ForgeThemeFamily family)
    {
        using var theme = ForgeThemeScope.Use(family);
        var model = new ManagedFileChooserViewModel(new ManagedFileDialogOptions())
        {
            Location = "test-folder",
            FileName = "test-image.png"
        };
        model.QuickLinks.Clear();
        model.QuickLinks.Add(new ManagedFileChooserItemViewModel { DisplayName = "test-link", Path = "link" });
        model.Items.Add(new ManagedFileChooserItemViewModel { DisplayName = "test-row", Size = 1024, Type = "test-kind" });
        var chooser = new ManagedFileChooser { DataContext = model };
        var window = new Window { Width = 820, Height = 560, Content = chooser };
        bool cancelled = false;
        model.CancelRequested += () => cancelled = true;
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var controls = chooser.GetVisualDescendants().ToArray();
            var texts = controls.OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("test-link", texts);
            Assert.Contains("test-row", texts);
            Assert.Contains("test-kind", texts);
            var size = new FileSizeStringConverter().Convert(1024L, typeof(string), null, System.Globalization.CultureInfo.CurrentCulture);
            Assert.Contains(size.ToString(), texts);
            var name = Assert.Single(controls.OfType<TextBox>(), box => box.Text == model.FileName);
            name.SetCurrentValue(TextBox.TextProperty, "changed.png");
            Assert.Equal("changed.png", model.FileName);
            var location = Assert.Single(controls.OfType<TextBox>(), box => box.Name == "Location");
            Assert.Equal(model.Location, location.Text);
            Assert.NotNull(Assert.Single(location.KeyBindings).Command);
            var cancel = Assert.Single(controls.OfType<Button>(), b => b.Parent is StackPanel panel && panel.Children.Count == 2 &&
                panel.Children[0] is Button ok && ok.Classes.Contains("accent") && panel.Children[1] == b);
            Assert.NotNull(cancel.Command);
            cancel.Command.Execute(null);
            Assert.True(cancelled);
        }
        finally
        {
            if (!cancelled) model.Cancel();
            window.Close();
        }
    }
}
