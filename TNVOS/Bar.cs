using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

partial class Shell
{
    readonly Button handle = new() { Content = "▲", Width = 70, Height = 20, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed, ToolTip = "Hide or show the buttons" };
    readonly Button arrow = new() { Content = "◀", Height = 30, Margin = new Thickness(3), ToolTip = "Hide or show the menu" };
    bool barHidden, sideHidden;

    static SolidColorBrush Paint(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    static object Face(string text)
    {
        var glyphs = new Dictionary<string, string> {
            ["Home"] = "\uE80F", ["Back"] = "\uE72B", ["Forward"] = "\uE72A", ["Reload"] = "\uE72C", ["Stop"] = "\uE711",
            ["New tab"] = "\uE710", ["Close tab"] = "\uE8BB", ["Open in Edge"] = "\uE8A7", ["Pop out app"] = "\uE8A7",
            ["Show Windows"] = "\uE7F4", ["Exit TNV OS"] = "\uE7E8" };
        if (!glyphs.TryGetValue(text, out var glyph)) return text;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), VerticalAlignment = VerticalAlignment.Center });
        if (text is "Home" or "Pop out app" or "Show Windows" or "Exit TNV OS")
            row.Children.Add(new TextBlock { Text = text, Margin = new Thickness(10, 0, 0, 0) });
        return row;
    }

    void Polish(DockPanel root)
    {
        Resources[typeof(Button)] = XamlReader.Parse(@"<Style TargetType='Button' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Setter Property='Foreground' Value='#EEF6FF'/><Setter Property='Background' Value='#FF132447'/>
<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
<Border x:Name='b' CornerRadius='12' BorderThickness='1.5' BorderBrush='#449CC4FF' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>
<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
<ControlTemplate.Triggers>
<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#4CC3FF'/><Setter TargetName='b' Property='Background' Value='#1B4F9C'/></Trigger>
<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#4CC3FF'/><Setter TargetName='b' Property='Background' Value='#1B4F9C'/></Trigger>
</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
        bar.Margin = new Thickness(0);
        bar.Background = Paint("#FF0A1630");
        side.Background = Paint("#FF0A1630");
        address.Background = Paint("#FF132447");
        address.Foreground = address.CaretBrush = Brushes.White;
        address.BorderBrush = Paint("#449CC4FF");
        address.Margin = new Thickness(6, 3, 6, 3);
        DockPanel.SetDock(handle, Dock.Top);
        root.Children.Add(handle);
        handle.Click += (s, e) => { barHidden = !barHidden; Chrome(current); };
        arrow.Click += (s, e) =>
        {
            sideHidden = !sideHidden;
            foreach (UIElement child in side.Children)
                if (child != arrow) child.Visibility = sideHidden ? Visibility.Collapsed : Visibility.Visible;
            side.Width = sideHidden ? 36 : 200;
            arrow.Content = sideHidden ? "▶" : "◀";
            Place();
        };
    }

    void Chrome(Microsoft.Web.WebView2.Wpf.WebView2 view)
    {
        var onPage = view != home;
        handle.Visibility = onPage ? Visibility.Visible : Visibility.Collapsed;
        handle.Content = barHidden ? "▼" : "▲";
        bar.Visibility = onPage && !barHidden ? Visibility.Visible : Visibility.Collapsed;
        foreach (var pair in pages) pair.Value.Background = Paint(pair.Key == view ? "#FF1784E8" : "#FF132447");
    }

    // fit the embedded app beside the side menu
    void Place()
    {
        if (embedded == IntPtr.Zero) return;
        GetClientRect(new WindowInteropHelper(this).Handle, out var r);
        var x = (int)(side.Width * VisualTreeHelper.GetDpi(this).DpiScaleX);
        MoveWindow(embedded, x, 0, r.right - x, r.bottom, true);
    }
}
