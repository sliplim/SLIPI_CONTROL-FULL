using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SlipiControl;

// Страница «Конструктор»: слои слева, холст в центре, настройки справа.
public sealed class CrosshairEditor : DockPanel
{
    readonly CrosshairManager manager;
    readonly Action back;
    readonly CrosshairStage stage = new();
    readonly StackPanel layers = new(), props = new();
    readonly CrosshairVisual preview = new();
    readonly TextBox name = Ui.Input("", 190);
    readonly TextBlock state = Ui.Label("", 11, Ui.Muted), zoomText = Ui.Label("", 12);
    readonly WrapPanel modes = new(), bottom = new();
    readonly Button undoButton, redoButton;
    readonly Stack<string> undo = new(), redo = new();
    NumberField fieldX, fieldY, fieldScale, fieldScaleX, fieldScaleY;
    CrosshairDoc doc;
    string saved, last, lastKey;
    long lastAt;
    bool builtIn, animation, loading;
    static CrosshairLayer clipboard;
    Point pressed;

    static readonly Dictionary<LayerType, (string Glyph, string Ru, string En)> Types = new()
    {
        [LayerType.Cross] = ("✛", "Перекрестие", "Cross"), [LayerType.Circle] = ("○", "Круг", "Circle"),
        [LayerType.Dot] = ("●", "Точка", "Dot"), [LayerType.Lines] = ("≡", "Линии", "Lines"),
        [LayerType.Square] = ("□", "Квадрат", "Square"), [LayerType.Triangle] = ("△", "Треугольник", "Triangle"),
        [LayerType.Arrows] = ("➤", "Стрелки", "Arrows"), [LayerType.Brackets] = ("( )", "Скобки", "Brackets"),
        [LayerType.Segments] = ("◌", "Сегменты", "Segments"), [LayerType.Chevron] = ("^", "Шеврон", "Chevron"),
        [LayerType.Custom] = ("✎", "Своя фигура", "Custom shape")
    };
    static string L(string ru, string en) => Ui.L(ru, en);
    static string TypeName(LayerType t) => L(Types[t].Ru, Types[t].En);

    public bool Dirty => doc != null && Snapshot() != saved;
    CrosshairLayer Current => stage.Selected >= 0 && stage.Selected < doc.Layers.Count ? doc.Layers[stage.Selected] : null;
    string Snapshot() => JsonSerializer.Serialize(doc, CrosshairStore.Json);

    public CrosshairEditor(CrosshairManager manager, CrosshairDoc source, Action back)
    {
        (this.manager, this.back) = (manager, back);
        builtIn = source.BuiltIn;
        doc = source.Clone();
        saved = last = Snapshot();
        // новый, ещё не сохранённый прицел
        if (!builtIn && manager.Data.Items.All(d => d.Id != doc.Id)) saved = "";

        // верхняя панель
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var left = new WrapPanel();
        left.Children.Add(Ui.Icon("\uE72B", () => { if (CanLeave()) back(); }, L("К библиотеке", "Back")));
        name.Text = doc.Name;
        name.MaxLength = 60;
        name.Margin = new Thickness(0, 0, 6, 6);
        name.TextChanged += (_, _) => Change(() => doc.Name = name.Text, "name");
        left.Children.Add(name);
        left.Children.Add(Ui.Button(L("Сохранить", "Save"), () => Save(), true, "Ctrl+S"));
        left.Children.Add(Ui.Button(L("Сохранить как", "Save as"), SaveAs));
        var right = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        undoButton = Ui.Icon("\uE7A7", Undo, L("Отменить (Ctrl+Z)", "Undo (Ctrl+Z)"));
        redoButton = Ui.Icon("\uE7A6", Redo, L("Повторить (Ctrl+Y)", "Redo (Ctrl+Y)"));
        right.Children.Add(undoButton);
        right.Children.Add(redoButton);
        right.Children.Add(Ui.Icon("\uE8C6", Cut, L("Вырезать слой (Ctrl+X)", "Cut layer (Ctrl+X)")));
        right.Children.Add(Ui.Icon("\uE8C8", Copy, L("Копировать слой (Ctrl+C)", "Copy layer (Ctrl+C)")));
        right.Children.Add(Ui.Icon("\uE77F", Paste, L("Вставить слой (Ctrl+V)", "Paste layer (Ctrl+V)")));
        DockPanel.SetDock(left, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        top.Children.Add(left);
        top.Children.Add(right);
        modes.HorizontalAlignment = HorizontalAlignment.Center;
        top.Children.Add(modes);
        SetDock(top, Dock.Top);
        Children.Add(top);
        SetDock(state, Dock.Bottom);
        state.Margin = new Thickness(2, 4, 0, 0);
        Children.Add(state);

        // слои
        var leftPanel = Ui.Card(new ScrollViewer { Content = layers, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 12, 8);
        leftPanel.Width = 190;
        leftPanel.Margin = new Thickness(0, 0, 8, 0);
        SetDock(leftPanel, Dock.Left);
        Children.Add(leftPanel);

        // настройки
        var rightPanel = Ui.Card(new ScrollViewer { Content = props, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 6, 0) }, 12, 10);
        rightPanel.Width = 262;
        rightPanel.Margin = new Thickness(8, 0, 0, 0);
        SetDock(rightPanel, Dock.Right);
        Children.Add(rightPanel);

        // холст
        var center = new Grid();
        center.Children.Add(stage);
        var previewCanvas = new Canvas { Width = 96, Height = 96, ClipToBounds = true };
        previewCanvas.Children.Add(preview);
        var previewCard = Ui.Card(previewCanvas, 10, 0);
        previewCard.Background = Ui.Field;
        previewCard.HorizontalAlignment = HorizontalAlignment.Right;
        previewCard.VerticalAlignment = VerticalAlignment.Top;
        previewCard.Margin = new Thickness(10);
        previewCard.ToolTip = L("Предпросмотр 1:1", "1:1 preview");
        center.Children.Add(previewCard);
        bottom.VerticalAlignment = VerticalAlignment.Bottom;
        bottom.HorizontalAlignment = HorizontalAlignment.Center;
        bottom.Margin = new Thickness(6);
        center.Children.Add(bottom);
        Children.Add(center);

        stage.Picked += i => { if (i != stage.Selected) Select(i); };
        stage.Edited += key =>
        {
            Record(key);
            if (Current is { } l) { fieldX?.Display(l.X); fieldY?.Display(l.Y); fieldScale?.Display(l.Scale); fieldScaleX?.Display(l.ScaleX); fieldScaleY?.Display(l.ScaleY); }
            Redraw();
        };
        stage.ZoomChanged += () => zoomText.Text = $"{stage.Zoom * 100:0}%";
        PreviewKeyDown += Keys;
        Loaded += (_, _) => stage.Focus();
        stage.Show(doc);
        Modes();
        Bottom();
        Rebuild();
        Ui.FadeIn(this);
    }

    // ---------- изменения и история ----------

    void Change(Action mutate, string key)
    {
        if (loading) return;
        mutate();
        Record(key);
        Redraw();
    }

    // подряд идущие правки одного параметра склеиваются в один шаг отмены
    void Record(string key)
    {
        var now = Snapshot();
        if (now == last) return;
        if (key != lastKey || Environment.TickCount64 - lastAt > 700) undo.Push(last);
        redo.Clear();
        (last, lastKey, lastAt) = (now, key, Environment.TickCount64);
        Status();
    }

    void Structural(Action mutate)
    {
        mutate();
        lastKey = null;
        Record(Guid.NewGuid().ToString());
        lastKey = null;
        Rebuild();
    }

    void Undo() => Travel(undo, redo);
    void Redo() => Travel(redo, undo);

    void Travel(Stack<string> from, Stack<string> to)
    {
        if (from.Count == 0) return;
        to.Push(last);
        last = from.Pop();
        lastKey = null;
        doc = JsonSerializer.Deserialize<CrosshairDoc>(last, CrosshairStore.Json);
        stage.Selected = Math.Min(stage.Selected, doc.Layers.Count - 1);
        loading = true;
        name.Text = doc.Name;
        loading = false;
        stage.Show(doc);
        Rebuild();
    }

    void Redraw()
    {
        stage.Refresh();
        var view = new CrosshairDoc { Layers = doc.Layers };
        var half = doc.Display.HalfPixel ? 0.5 : 0;
        preview.RenderTransform = new TranslateTransform(48 + half, 48 + half);
        preview.Show(view, animation && stage.Animate);
        Status();
    }

    void Status()
    {
        undoButton.IsEnabled = undo.Count > 0;
        redoButton.IsEnabled = redo.Count > 0;
        state.Text = (Dirty ? L("● Есть несохранённые изменения", "● Unsaved changes") : L("Сохранено", "Saved"))
            + (builtIn ? L("   ·   встроенный прицел: сохранится как ваша копия", "   ·   built-in: saves as your copy") : "")
            + L("   ·   колесо — масштаб, Ctrl+колесо на поле — шаг, стрелки — 1 px, правая кнопка — панорама",
                "   ·   wheel zooms, Ctrl+wheel on a field steps, arrows move 1 px, right-drag pans");
        state.ToolTip = state.Text;
    }

    void Rebuild()
    {
        Layers();
        Props();
        Redraw();
        zoomText.Text = $"{stage.Zoom * 100:0}%";
    }

    void Select(int index)
    {
        stage.Selected = index;
        Layers();
        Props();
        stage.Refresh();
    }

    // ---------- сохранение ----------

    bool Save()
    {
        Keyboard.ClearFocus();
        if (builtIn)
        {
            doc.Id = Guid.NewGuid().ToString("N");
            doc.Favorite = false;
            builtIn = false;
        }
        else if (manager.Data.Items.FirstOrDefault(d => d.Id == doc.Id) is { } stored) doc.Favorite = stored.Favorite;
        try
        {
            manager.Store(doc);
        }
        catch (Exception e)
        {
            MessageBox.Show(L("Не удалось сохранить: ", "Save failed: ") + e.Message, "SLIPI CONTROL");
            return false;
        }
        loading = true;
        name.Text = doc.Name;
        loading = false;
        saved = last = Snapshot();
        Status();
        stage.Focus();
        return true;
    }

    void SaveAs()
    {
        if (Ui.Ask(L("Сохранить как новый", "Save as new"), doc.Name + L(" (копия)", " (copy)")) is not { } value) return;
        doc = manager.Copy(doc, value);
        builtIn = false;
        undo.Clear();
        redo.Clear();
        stage.Show(doc);
        Save();
        Rebuild();
    }

    public bool CanLeave()
    {
        if (!Dirty) return true;
        var answer = MessageBox.Show(L("Сохранить изменения в прицеле?", "Save changes to the crosshair?"), "SLIPI CONTROL", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || answer == MessageBoxResult.Yes && Save();
    }

    // ---------- слои ----------

    void AddLayer(CrosshairLayer layer) => Structural(() =>
    {
        var at = Math.Max(0, stage.Selected);
        doc.Layers.Insert(Math.Min(at, doc.Layers.Count), layer);
        stage.Selected = Math.Min(at, doc.Layers.Count - 1);
    });

    static CrosshairLayer CloneLayer(CrosshairLayer l) =>
        JsonSerializer.Deserialize<CrosshairLayer>(JsonSerializer.Serialize(l, CrosshairStore.Json), CrosshairStore.Json);

    void Duplicate()
    {
        if (Current is not { } l || doc.Layers.Count >= 64) return;
        var copy = CloneLayer(l);
        copy.Name += " 2";
        copy.Locked = false;
        AddLayer(copy);
    }

    void Delete()
    {
        if (Current is not { Locked: false }) return;
        Structural(() => { doc.Layers.RemoveAt(stage.Selected); stage.Selected = Math.Min(stage.Selected, doc.Layers.Count - 1); });
    }

    void Copy() { if (Current is { } l) clipboard = CloneLayer(l); }
    void Cut() { if (Current is { Locked: false }) { Copy(); Delete(); } }
    void Paste() { if (clipboard != null && doc.Layers.Count < 64) AddLayer(CloneLayer(clipboard)); }

    void MoveLayer(int from, int to)
    {
        if (from < 0 || to < 0 || from >= doc.Layers.Count || to >= doc.Layers.Count || from == to) return;
        Structural(() =>
        {
            var layer = doc.Layers[from];
            doc.Layers.RemoveAt(from);
            doc.Layers.Insert(to, layer);
            stage.Selected = to;
        });
    }

    void Layers()
    {
        layers.Children.Clear();
        layers.Children.Add(Ui.Head(L("Слои", "Layers")));
        for (var n = 0; n < doc.Layers.Count; n++)
        {
            var i = n;
            var layer = doc.Layers[i];
            var row = new DockPanel { Background = Brushes.Transparent };
            var lockButton = Ui.Icon(layer.Locked ? "\uE72E" : "\uE785", () => Structural(() => layer.Locked = !layer.Locked), L("Блокировка", "Lock"));
            var eye = Ui.Icon(layer.Visible ? "\uE7B3" : "\uED1A", () => Structural(() => layer.Visible = !layer.Visible), L("Видимость", "Visibility"));
            foreach (var b in new[] { lockButton, eye })
            {
                b.Background = Brushes.Transparent;
                b.Padding = new Thickness(3);
                b.Margin = new Thickness(0);
                b.Opacity = b == eye && !layer.Visible || b == lockButton && !layer.Locked ? 0.4 : 1;
                SetDock(b, Dock.Right);
                row.Children.Add(b);
            }
            var icon = Ui.Label(Types[layer.Type].Glyph, 13);
            icon.Width = 26;
            row.Children.Add(icon);
            row.Children.Add(Ui.Label(layer.Name));

            var card = new Border
            {
                Child = row, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 7, 4, 7), Margin = new Thickness(0, 0, 0, 5),
                Background = i == stage.Selected ? Ui.Fill : Ui.Raised, BorderThickness = new Thickness(3, 0, 0, 0),
                BorderBrush = i == stage.Selected ? Ui.Accent : Brushes.Transparent, AllowDrop = true, Cursor = Cursors.Hand,
                ToolTip = L("Двойной щелчок — переименовать, перетащите — изменить порядок", "Double-click to rename, drag to reorder")
            };
            card.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2) { Rename(layer); e.Handled = true; return; }
                pressed = e.GetPosition(this);
                stage.Focus();
            };
            card.MouseLeftButtonUp += (_, _) => Select(i);
            card.MouseMove += (_, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(this) - pressed).Length > 8)
                    DragDrop.DoDragDrop(card, new DataObject("slipi-layer", i), DragDropEffects.Move);
            };
            card.Drop += (_, e) => { if (e.Data.GetData("slipi-layer") is int from) MoveLayer(from, i); };
            layers.Children.Add(card);
        }

        var actions = new WrapPanel();
        actions.Children.Add(Ui.Icon("\uE70E", () => MoveLayer(stage.Selected, stage.Selected - 1), L("Выше", "Move up")));
        actions.Children.Add(Ui.Icon("\uE70D", () => MoveLayer(stage.Selected, stage.Selected + 1), L("Ниже", "Move down")));
        actions.Children.Add(Ui.Icon("\uE8C8", Duplicate, L("Дублировать (Ctrl+D)", "Duplicate (Ctrl+D)")));
        actions.Children.Add(Ui.Icon("\uE74D", Delete, L("Удалить (Delete)", "Delete (Del)")));
        layers.Children.Add(actions);

        Button add = null;
        add = Ui.Button("+ " + L("Новый слой", "New layer"), () => Ui.Menu(add, Types.Keys.Select(type =>
            (Types[type].Glyph + "   " + TypeName(type), (Action)(() => { if (doc.Layers.Count < 64) AddLayer(CrosshairLayer.Create(type)); }))).ToArray()));
        add.HorizontalAlignment = HorizontalAlignment.Stretch;
        add.Margin = new Thickness(0, 4, 0, 0);
        layers.Children.Add(add);
    }

    void Rename(CrosshairLayer layer)
    {
        if (Ui.Ask(L("Название слоя", "Layer name"), layer.Name) is { } value) Structural(() => layer.Name = value);
    }

    // ---------- правая панель ----------

    NumberField Number(string label, double value, double min, double max, string unit, Action<double> set, double step = 1, double scale = 1)
    {
        var layer = Current;
        var field = new NumberField(value * scale, min, max, step, unit, v => Change(() => set(v / scale), "p" + stage.Selected + label));
        field.IsEnabled = layer?.Locked != true;
        props.Children.Add(Ui.Row(label, field));
        return field;
    }

    void Color_(string label, string value, Action<string> set)
    {
        var swatch = ColorPicker.Swatch(value, hex => Change(() => set(hex), "c" + stage.Selected + label));
        swatch.IsEnabled = Current?.Locked != true;
        swatch.Margin = new Thickness(0);
        props.Children.Add(Ui.Row(label, swatch));
    }

    void Choices<T>(IEnumerable<(T, string)> options, T current, Action<T> pick)
    {
        var chips = Ui.Chips(options, current, v => { if (Current?.Locked != true) Structural(() => pick(v)); });
        props.Children.Add(chips);
    }

    void Head(string text) => props.Children.Add(Ui.Head(text));

    void Props()
    {
        props.Children.Clear();
        fieldX = fieldY = fieldScale = fieldScaleX = fieldScaleY = null;
        if (Current is not { } l)
        {
            props.Children.Add(new TextBlock { Text = L("Выберите слой слева или на холсте.", "Select a layer."), Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap });
            return;
        }
        if (l.Locked) props.Children.Add(Ui.Label(L("🔒 Слой заблокирован", "🔒 Layer is locked"), 11, Ui.Accent));
        if (animation) { AnimationProps(l); return; }

        var type = l.Type;
        Head(L("Форма", "Shape"));
        Choices(Types.Keys.Select(t => (t, Types[t].Glyph)), type, t =>
        {
            // новая форма берёт свою геометрию, цвета и трансформация остаются
            var fresh = CrosshairLayer.Create(t);
            if (l.Name == CrosshairLayer.Create(l.Type).Name) l.Name = fresh.Name;
            (l.Type, l.Variant, l.Count, l.Length, l.Size, l.Radius, l.Gap, l.Thickness, l.Rounding, l.Points) =
                (t, fresh.Variant, fresh.Count, fresh.Length, fresh.Size, fresh.Radius, fresh.Gap, fresh.Thickness, fresh.Rounding, fresh.Points);
        });
        props.Children.Add(Ui.Label(TypeName(type), 11, Ui.Muted));

        if (type == LayerType.Cross) Choices([("", L("Полный", "Full")), ("T", L("T-образный", "T-shape"))], l.Variant, v => l.Variant = v);
        if (type == LayerType.Arrows) Choices([("In", L("Внутрь", "Inward")), ("Out", L("Наружу", "Outward"))], l.Variant, v => l.Variant = v);
        if (type == LayerType.Brackets) Choices([("Round", L("Круглые", "Round")), ("Square", L("Квадратные", "Square")), ("Corner", L("Уголки", "Corners"))], l.Variant, v => l.Variant = v);

        if (type is LayerType.Cross or LayerType.Lines or LayerType.Dot or LayerType.Triangle or LayerType.Arrows or LayerType.Chevron)
            Number(type == LayerType.Lines ? L("Линии", "Lines") : L("Лучи", "Rays"), l.Count, 1, 16, "", v => l.Count = (int)v);
        if (type == LayerType.Segments) Number(L("Сегменты", "Segments"), l.Segments, 1, 36, "", v => l.Segments = (int)v);
        if (type is not (LayerType.Dot or LayerType.Arrows))
            Choices([(LineStyle.Solid, L("Сплошная", "Solid")), (LineStyle.Dashed, L("Пунктир", "Dashed")), (LineStyle.Dotted, L("Точки", "Dotted"))], l.LineStyle, v => l.LineStyle = v);

        Head(L("Геометрия", "Geometry"));
        var roundBrackets = type == LayerType.Brackets && l.Variant == "Round";
        if (type is LayerType.Cross or LayerType.Lines or LayerType.Arrows or LayerType.Chevron || type == LayerType.Brackets)
            Number(roundBrackets ? L("Дуга", "Arc") : L("Длина", "Length"), l.Length, 0, roundBrackets ? 179 : 100, roundBrackets ? "°" : "px", v => l.Length = v);
        if (type != LayerType.Dot)
            Number(L("Толщина", "Thickness"), l.Thickness, 0, 32, "px", v => l.Thickness = v);
        if (type is LayerType.Cross or LayerType.Lines or LayerType.Arrows or LayerType.Chevron or LayerType.Segments || type == LayerType.Brackets && l.Variant == "Square")
            Number(L("Зазор", "Gap"), l.Gap, 0, 100, "px", v => l.Gap = v);
        if (type is LayerType.Dot or LayerType.Square or LayerType.Triangle or LayerType.Arrows or LayerType.Chevron || type == LayerType.Brackets && !roundBrackets)
            Number(L("Размер", "Size"), l.Size, 0, 100, "px", v => l.Size = v);
        if (type is LayerType.Circle or LayerType.Segments or LayerType.Triangle || roundBrackets || type == LayerType.Dot)
            Number(L("Радиус", "Radius"), l.Radius, 0, 100, "px", v => l.Radius = v);
        if (type == LayerType.Lines) Number(L("Расстояние", "Spacing"), l.Spacing, 0, 50, "px", v => l.Spacing = v);
        Number(L("Поворот", "Rotation"), l.Rotation, -180, 180, "°", v => l.Rotation = v);
        Number(L("Скругление", "Rounding"), l.Rounding, 0, 100, "%", v => l.Rounding = v, 1, 100);
        if (type == LayerType.Custom)
            props.Children.Add(new TextBlock { Text = L("Тяните вершины; двойной щелчок добавляет, правый удаляет. Толщина 0 — заливка.", "Drag points; double-click adds, right-click removes. Thickness 0 fills."), Foreground = Ui.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap });

        Head(L("Заливка", "Fill"));
        Color_(L("Цвет", "Color"), l.FillColor, v => l.FillColor = v);
        Number(L("Непрозрачность", "Opacity"), l.FillOpacity, 0, 100, "%", v => l.FillOpacity = v, 1, 100);
        Number(L("Размытие", "Blur"), l.FillBlur, 0, 20, "px", v => l.FillBlur = v);

        Head(L("Контур", "Outline"));
        Color_(L("Цвет", "Color"), l.OutlineColor, v => l.OutlineColor = v);
        Number(L("Непрозрачность", "Opacity"), l.OutlineOpacity, 0, 100, "%", v => l.OutlineOpacity = v, 1, 100);
        Number(L("Толщина", "Width"), l.OutlineWidth, 0, 10, "px", v => l.OutlineWidth = v);
        Number(L("Размытие", "Blur"), l.OutlineBlur, 0, 20, "px", v => l.OutlineBlur = v);

        Head(L("Трансформ", "Transform"));
        fieldX = Number(L("Поз. X", "Pos. X"), l.X, -100, 100, "", v => l.X = v);
        fieldY = Number(L("Поз. Y", "Pos. Y"), l.Y, -100, 100, "", v => l.Y = v);
        fieldScaleX = Number(L("Масштаб X", "Scale X"), l.ScaleX, 0.1, 10, "×", v => l.ScaleX = v, 0.05);
        fieldScaleY = Number(L("Масштаб Y", "Scale Y"), l.ScaleY, 0.1, 10, "×", v => l.ScaleY = v, 0.05);
        fieldScale = Number(L("Масштаб", "Scale"), l.Scale, 0.1, 10, "×", v => l.Scale = v, 0.05);
        Number(L("Поворот", "Rotation"), l.Angle, -180, 180, "°", v => l.Angle = v);
        props.Children.Add(Ui.Switch(L("Смещение на полпикселя", "Half-pixel offset"), doc.Display.HalfPixel, v => Change(() => doc.Display.HalfPixel = v, "half")));
    }

    void AnimationProps(CrosshairLayer l)
    {
        var a = l.Animation;
        Head(L("Анимация слоя", "Layer animation"));
        props.Children.Add(Ui.Switch(L("Включена", "Enabled"), a.Enabled, v => { if (!l.Locked) Change(() => a.Enabled = v, "anim"); }));
        props.Children.Add(Ui.Button(stage.Animate ? L("■ Остановить", "■ Stop") : L("▶ Предпросмотр", "▶ Preview"), () =>
        {
            stage.Animate = !stage.Animate;
            Props();
            Redraw();
        }, true));
        Head(L("Прозрачность", "Opacity"));
        Number(L("От", "From"), a.OpacityFrom, 0, 100, "%", v => a.OpacityFrom = v, 1, 100);
        Number(L("До", "To"), a.OpacityTo, 0, 100, "%", v => a.OpacityTo = v, 1, 100);
        Head(L("Масштаб", "Scale"));
        Number(L("От ", "From "), a.ScaleFrom, 0.1, 5, "×", v => a.ScaleFrom = v, 0.05);
        Number(L("До ", "To "), a.ScaleTo, 0.1, 5, "×", v => a.ScaleTo = v, 0.05);
        Head(L("Время", "Timing"));
        Number(L("Поворот за цикл", "Spin per cycle"), a.Spin, -360, 360, "°", v => a.Spin = v);
        Number(L("Длительность", "Duration"), a.Duration, 0.1, 10, L(" с", " s"), v => a.Duration = v, 0.1);
        Number(L("Скорость", "Speed"), a.Speed, 0.1, 5, "×", v => a.Speed = v, 0.1);
    }

    // ---------- нижняя панель, режимы, клавиши ----------

    void Modes()
    {
        modes.Children.Clear();
        foreach (var (value, text) in new[] { (false, "✎ " + L("Конструктор", "Editor")), (true, "◷ " + L("Анимация", "Animation")) })
        {
            var b = Ui.Button(text, () => { animation = value; stage.Animate = value; Modes(); Props(); Redraw(); });
            if (value == animation) b.BorderBrush = Ui.Accent;
            modes.Children.Add(b);
        }
    }

    void Bottom()
    {
        bottom.Children.Clear();
        Button Toggle(string text, bool on, Action click, string tip)
        {
            var b = Ui.Button(text, () => { click(); Bottom(); stage.Refresh(); }, false, tip);
            if (on) b.BorderBrush = Ui.Accent;
            bottom.Children.Add(b);
            return b;
        }
        Toggle("▦", stage.ShowGrid, () => stage.ShowGrid = !stage.ShowGrid, L("Сетка", "Grid"));
        Toggle("⌗ " + L("Привязка", "Snap"), stage.Snap, () => stage.Snap = !stage.Snap, L("Привязка к сетке", "Snap to grid"));
        Toggle($"{stage.GridSize}px", false, () => stage.GridSize = stage.GridSize switch { 1 => 2, 2 => 4, 4 => 8, _ => 1 }, L("Шаг сетки", "Grid size"));
        Toggle("◎", false, stage.Recenter, L("По центру", "Center"));
        Toggle("−", false, () => stage.ZoomTo(stage.Zoom / 1.25), L("Уменьшить", "Zoom out"));
        zoomText.Text = $"{stage.Zoom * 100:0}%";
        zoomText.Width = 48;
        zoomText.TextAlignment = TextAlignment.Center;
        zoomText.Margin = new Thickness(0, 0, 6, 6);
        bottom.Children.Add(zoomText);
        Toggle("+", false, () => stage.ZoomTo(stage.Zoom * 1.25), L("Увеличить", "Zoom in"));
    }

    void Keys(object sender, KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        if (alt) return;
        if (ctrl && e.Key == Key.S) { Save(); e.Handled = true; return; }
        if (Keyboard.FocusedElement is TextBox) return;   // в полях ввода клавиши работают как обычно
        e.Handled = true;
        if (ctrl && e.Key == Key.Z) Undo();
        else if (ctrl && e.Key == Key.Y) Redo();
        else if (ctrl && e.Key == Key.D) Duplicate();
        else if (ctrl && e.Key == Key.C) Copy();
        else if (ctrl && e.Key == Key.X) Cut();
        else if (ctrl && e.Key == Key.V) Paste();
        else if (e.Key == Key.Delete) Delete();
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down && Current is { Locked: false } l)
        {
            var step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
            Change(() =>
            {
                l.X = Math.Clamp(l.X + (e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0), -500, 500);
                l.Y = Math.Clamp(l.Y + (e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0), -500, 500);
            }, "nudge" + stage.Selected);
            fieldX?.Display(l.X);
            fieldY?.Display(l.Y);
        }
        else e.Handled = false;
    }
}
