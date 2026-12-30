using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SlipiControl;

// Общие элементы интерфейса раздела «Прицелы».
public static class Ui
{
    public static string L(string ru, string en) => Tr.English ? en : ru;
    public static SolidColorBrush Rgb(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    public static readonly Brush Panel = Rgb("#19171F"), Field = Rgb("#0F0E13"), Raised = Rgb("#27232F"),
        Line = Rgb("#2C2739"), Fill = Rgb("#332A55"), Accent = Rgb("#8B5CF6"), Text = Rgb("#E8E9EB"), Muted = Rgb("#8F899E");

    static readonly ControlTemplate ButtonTemplate = (ControlTemplate)XamlReader.Parse("""
<ControlTemplate TargetType="Button" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
 <Border x:Name="b" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="9" Padding="{TemplateBinding Padding}">
  <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/>
 </Border>
 <ControlTemplate.Triggers>
  <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="#8B5CF6"/></Trigger>
  <Trigger Property="IsPressed" Value="True"><Setter TargetName="b" Property="Opacity" Value="0.7"/></Trigger>
  <Trigger Property="IsEnabled" Value="False"><Setter TargetName="b" Property="Opacity" Value="0.35"/></Trigger>
 </ControlTemplate.Triggers>
</ControlTemplate>
""");

    public static Button Button(object content, Action click, bool primary = false, string tip = null)
    {
        var b = new Button
        {
            Template = ButtonTemplate, Content = content, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 6, 6),
            Background = primary ? Accent : Raised, BorderBrush = Brushes.Transparent, Foreground = Text, ToolTip = tip,
            Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Center, Focusable = false
        };
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Icon(string glyph, Action click, string tip)
    {
        var b = Button(Glyph(glyph), click, false, tip);
        b.Padding = new Thickness(8, 6, 8, 6);
        return b;
    }

    public static TextBlock Glyph(string glyph, double size = 13) => new()
        { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    public static TextBlock Label(string text, double size = 12, Brush color = null) => new()
        { Text = text, FontSize = size, Foreground = color ?? Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    public static TextBlock Head(string text) => new()
        { Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 8) };

    public static TextBox Input(string text, double width = double.NaN) => new()
    {
        Text = text, Width = width, Padding = new Thickness(9, 6, 9, 6), Background = Field, Foreground = Text,
        CaretBrush = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(1), VerticalContentAlignment = VerticalAlignment.Center
    };

    public static Border Card(UIElement child, double radius = 12, double padding = 10) => new()
        { Child = child, Background = Panel, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(radius), Padding = new Thickness(padding) };

    public static FrameworkElement Row(string label, FrameworkElement control)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var text = Label(label, 11, Muted);
        text.Width = 92;
        text.ToolTip = label;
        row.Children.Add(text);
        row.Children.Add(control);
        return row;
    }

    public static CheckBox Switch(string text, bool value, Action<bool> changed)
    {
        var box = new CheckBox { Content = Label(text, 11, Muted), IsChecked = value, Focusable = false };
        box.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
        box.Click += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    // ряд переключаемых кнопок вместо выпадающего списка
    public static WrapPanel Chips<T>(IEnumerable<(T Value, string Text)> options, T current, Action<T> pick)
    {
        var panel = new WrapPanel();
        foreach (var (value, text) in options)
        {
            var b = Button(text, () => pick(value), Equals(value, current));
            b.Padding = new Thickness(9, 4, 9, 4);
            b.FontSize = 11;
            panel.Children.Add(b);
        }
        return panel;
    }

    public static void FadeIn(UIElement element) =>
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));

    public static void Menu(UIElement anchor, params (string Text, Action Run)[] items)
    {
        var stack = new StackPanel { MinWidth = 180 };
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
        foreach (var (text, run) in items)
        {
            var b = Button(text, () => { popup.IsOpen = false; run(); });
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Background = Brushes.Transparent;
            b.Margin = new Thickness(0);
            stack.Children.Add(b);
        }
        var card = Card(stack, 12, 5);
        card.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, Text);
        popup.Child = card;
        popup.IsOpen = true;
    }

    // маленькое окно ввода строки; null, если отменили
    public static string Ask(string title, string value = "")
    {
        var input = Input(value, 300);
        input.MaxLength = 60;
        var window = new Window
        {
            Title = title, Owner = Application.Current.MainWindow, SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Rgb("#121116"), Foreground = Text, ShowInTaskbar = false
        };
        var stack = new StackPanel { Margin = new Thickness(16) };
        stack.Children.Add(Label(title, 14));
        input.Margin = new Thickness(0, 10, 0, 12);
        stack.Children.Add(input);
        var ok = Button("OK", () => window.DialogResult = true, true);
        ok.IsDefault = true;
        var cancel = Button(L("Отмена", "Cancel"), () => window.DialogResult = false);
        cancel.IsCancel = true;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.Add(ok);
        row.Children.Add(cancel);
        stack.Children.Add(row);
        window.Content = stack;
        window.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return window.ShowDialog() == true && input.Text.Trim().Length > 0 ? input.Text.Trim() : null;
    }
}

// Поле как в Hudsight: тянуть — ползунок, щелчок — ручной ввод, колесо — шаг.
public sealed class NumberField : Border
{
    readonly Grid grid = new() { Background = Brushes.Transparent };
    readonly Rectangle bar = new() { Fill = Ui.Fill, HorizontalAlignment = HorizontalAlignment.Left, RadiusX = 6, RadiusY = 6 };
    readonly TextBlock label = new() { FontFamily = new FontFamily("Consolas"), FontSize = 12, Foreground = Ui.Text, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
    readonly TextBox input = Ui.Input("");
    readonly double min, max, step;
    readonly string unit;
    readonly Action<double> changed;
    double value, pressX;
    bool pressed, dragged;

    public NumberField(double value, double min, double max, double step, string unit, Action<double> changed)
    {
        (this.value, this.min, this.max, this.step, this.unit, this.changed) = (value, min, max, step, unit, changed);
        Background = Ui.Field;
        BorderBrush = Ui.Line;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(7);
        Height = 26;
        Cursor = Cursors.SizeWE;
        input.Visibility = Visibility.Collapsed;
        input.Padding = new Thickness(6, 2, 6, 2);
        input.BorderThickness = new Thickness(0);
        grid.Children.Add(bar);
        grid.Children.Add(label);
        grid.Children.Add(input);
        Child = grid;

        SizeChanged += (_, _) => Draw();
        MouseLeftButtonDown += (_, e) =>
        {
            if (input.IsVisible) return;
            pressed = true; dragged = false; pressX = e.GetPosition(this).X;
            CaptureMouse();
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (!pressed) return;
            var x = e.GetPosition(this).X;
            if (!dragged && Math.Abs(x - pressX) < 3) return;
            dragged = true;
            Set(min + Math.Clamp(x / Math.Max(1, ActualWidth), 0, 1) * (max - min));
        };
        MouseLeftButtonUp += (_, _) =>
        {
            if (!pressed) return;
            pressed = false;
            ReleaseMouseCapture();
            if (!dragged) Edit();
        };
        LostMouseCapture += (_, _) => pressed = false;
        MouseWheel += (_, e) =>
        {
            // колесо меняет значение только с Ctrl, иначе листается панель
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            Set(this.value + Math.Sign(e.Delta) * step);
            e.Handled = true;
        };
        input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Commit();
            else if (e.Key == Key.Escape) { input.Visibility = Visibility.Collapsed; e.Handled = true; }
        };
        input.LostKeyboardFocus += (_, _) => Commit();
        Draw();
    }

    void Edit()
    {
        input.Text = value.ToString("0.##", CultureInfo.InvariantCulture);
        input.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => { input.Focus(); input.SelectAll(); });
    }

    void Commit()
    {
        if (input.Visibility != Visibility.Visible) return;
        input.Visibility = Visibility.Collapsed;
        if (double.TryParse(input.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v))
            Set(v, false);
    }

    void Set(double v, bool snap = true)
    {
        if (snap) v = Math.Round(v / step) * step;
        v = Math.Round(Math.Clamp(v, min, max), 2);
        if (v == value) return;
        value = v;
        Draw();
        changed(v);
    }

    // обновить без вызова события (после перетаскивания на холсте)
    public void Display(double v) { value = v; Draw(); }

    void Draw()
    {
        label.Text = value.ToString("0.##", CultureInfo.InvariantCulture) + unit;
        bar.Width = Math.Max(0, Math.Clamp((value - min) / (max - min), 0, 1) * (ActualWidth - 2));
    }
}

// Выбор цвета: квадрат насыщенности, полоса оттенка, HEX и готовые цвета.
public static class ColorPicker
{
    public static Button Swatch(string hex, Action<string> changed)
    {
        var current = CrosshairGeometry.Parse(hex, Colors.White);
        var square = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(current), BorderBrush = Ui.Line, BorderThickness = new Thickness(1) };
        var text = Ui.Label(Hex(current)[1..], 12);
        text.FontFamily = new FontFamily("Consolas");
        text.Margin = new Thickness(0, 0, 8, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(text);
        row.Children.Add(square);
        Button button = null;
        button = Ui.Button(row, () => Open(button, current, c =>
        {
            current = c;
            square.Background = new SolidColorBrush(c);
            text.Text = Hex(c)[1..];
            changed(Hex(c));
        }));
        button.Padding = new Thickness(8, 3, 8, 3);
        button.HorizontalContentAlignment = HorizontalAlignment.Right;
        return button;
    }

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    static void Open(UIElement anchor, Color start, Action<Color> changed)
    {
        var (h, s, v) = ToHsv(start);
        const double W = 220, H = 140;
        var area = new Grid { Width = W, Height = H, Cursor = Cursors.Cross, ClipToBounds = true };
        var baseLayer = new Rectangle();
        area.Children.Add(baseLayer);
        area.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) });
        area.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
        var dot = new Ellipse { Width = 10, Height = 10, Stroke = Brushes.White, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        area.Children.Add(dot);
        var rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (var i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(FromHsv(i * 60, 1, 1), i / 6.0));
        var hue = new Slider { Minimum = 0, Maximum = 359, Value = h, Width = W, Background = rainbow, Height = 18, IsMoveToPointEnabled = true, Margin = new Thickness(0, 8, 0, 8) };
        var hex = Ui.Input(Hex(start), W);
        hex.MaxLength = 7;

        void Place()
        {
            baseLayer.Fill = new SolidColorBrush(FromHsv(h, 1, 1));
            dot.Margin = new Thickness(s * W - 5, (1 - v) * H - 5, 0, 0);
        }
        void Emit()
        {
            Place();
            var c = FromHsv(h, s, v);
            hex.Text = Hex(c);
            changed(c);
        }
        void Pick(MouseEventArgs e)
        {
            var p = e.GetPosition(area);
            s = Math.Clamp(p.X / W, 0, 1);
            v = 1 - Math.Clamp(p.Y / H, 0, 1);
            Emit();
        }
        area.MouseLeftButtonDown += (_, e) => { area.CaptureMouse(); Pick(e); };
        area.MouseMove += (_, e) => { if (area.IsMouseCaptured) Pick(e); };
        area.MouseLeftButtonUp += (_, _) => area.ReleaseMouseCapture();
        hue.ValueChanged += (_, e) => { h = e.NewValue; Emit(); };

        void Apply(Color c)
        {
            (h, s, v) = ToHsv(c);
            Place();
            hex.Text = Hex(c);
            changed(c);
        }
        hex.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            var text = hex.Text.Trim().TrimStart('#');
            if (text.Length == 6 && int.TryParse(text, NumberStyles.HexNumber, null, out var n))
                Apply(Color.FromRgb((byte)(n >> 16), (byte)(n >> 8), (byte)n));
        };

        var swatches = new WrapPanel { Width = W, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var preset in new[] { "#FFFFFF", "#000000", "#FF2D55", "#FF4655", "#FFB000", "#FFD400", "#39FF14", "#00E5FF", "#3B82F6", "#8B5CF6", "#A855F7", "#FF3DCB" })
        {
            var b = Ui.Button(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = Ui.Rgb(preset) },
                () => Apply(CrosshairGeometry.Parse(preset, Colors.White)));
            b.Padding = new Thickness(1);
            b.Margin = new Thickness(0, 0, 4, 4);
            swatches.Children.Add(b);
        }

        var stack = new StackPanel();
        stack.Children.Add(area);
        stack.Children.Add(hue);
        stack.Children.Add(hex);
        stack.Children.Add(swatches);
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Left, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade, Child = Ui.Card(stack) };
        Place();
        popup.IsOpen = true;
    }

    static Color FromHsv(double h, double s, double v)
    {
        double F(double n) { var k = (n + h / 60) % 6; return v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)); }
        return Color.FromRgb((byte)Math.Round(F(5) * 255), (byte)Math.Round(F(3) * 255), (byte)Math.Round(F(1) * 255));
    }

    static (double H, double S, double V) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var d = max - Math.Min(r, Math.Min(g, b));
        var h = d == 0 ? 0 : max == r ? 60 * ((g - b) / d % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return ((h + 360) % 360, max == 0 ? 0 : d / max, max);
    }
}
