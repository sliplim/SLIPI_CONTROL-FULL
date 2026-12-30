using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SlipiControl;

// Страница «Библиотека»: категории, поиск, карточки и панель выбранного прицела.
public sealed class CrosshairLibraryView : DockPanel
{
    const string All = "*all", Fav = "*fav", Mine = "*mine";

    readonly CrosshairManager manager;
    readonly Action<CrosshairDoc> edit;
    readonly Func<FrameworkElement> hotkey;
    readonly TextBox search = Ui.Input("", 210);
    readonly WrapPanel chips = new() { Margin = new Thickness(0, 0, 0, 6) };
    readonly WrapPanel cards = new();
    readonly Border side = new() { Width = 262, Margin = new Thickness(10, 0, 0, 0) };
    readonly TextBlock empty = Ui.Label("", 13, Ui.Muted);
    readonly Dictionary<string, Border> cache = new();
    string category = All, selected;
    int sort;

    public CrosshairLibraryView(CrosshairManager manager, Action<CrosshairDoc> edit, Func<FrameworkElement> hotkey)
    {
        (this.manager, this.edit, this.hotkey) = (manager, edit, hotkey);
        selected = manager.Active?.Id;

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var tools = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var hint = Ui.Label(Ui.L("Поиск прицелов", "Search"), 12, Ui.Muted);
        hint.IsHitTestVisible = false;
        hint.Margin = new Thickness(12, 0, 0, 0);
        var box = new Grid { Margin = new Thickness(0, 0, 6, 6) };
        box.Children.Add(search);
        box.Children.Add(hint);
        search.TextChanged += (_, _) => { hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Cards(); };
        tools.Children.Add(box);
        Button order = null;
        order = Ui.Icon("\uE8CB", () => Ui.Menu(order,
            (Ui.L("Как в библиотеке", "Default"), () => Sort(0)), (Ui.L("Название А → Я", "Name A → Z"), () => Sort(1)),
            (Ui.L("Название Я → А", "Name Z → A"), () => Sort(2)), (Ui.L("Сначала избранные", "Favorites first"), () => Sort(3)),
            (Ui.L("По категориям", "By category"), () => Sort(4))), Ui.L("Сортировка", "Sort"));
        tools.Children.Add(order);
        tools.Children.Add(Ui.Icon("\uE72C", RestoreBuiltins, Ui.L("Вернуть удалённые встроенные", "Restore removed built-ins")));
        tools.Children.Add(Ui.Button("↓ " + Ui.L("Импорт", "Import"), Import));
        Button backup = null;
        backup = Ui.Button(Ui.L("Копия ▾", "Backup ▾"), () => Ui.Menu(backup,
            (Ui.L("Создать резервную копию", "Back up library"), Backup), (Ui.L("Восстановить из копии", "Restore library"), Restore)));
        tools.Children.Add(backup);
        tools.Children.Add(Ui.Button("+ " + Ui.L("Новый прицел", "New crosshair"), New, true));
        var title = Ui.Label(Ui.L("Библиотека прицелов", "Crosshair library"), 20);
        title.FontWeight = FontWeights.SemiBold;
        title.VerticalAlignment = VerticalAlignment.Top;
        title.Margin = new Thickness(0, 4, 12, 0);
        DockPanel.SetDock(title, Dock.Left);
        header.Children.Add(title);
        header.Children.Add(tools);

        DockPanel.SetDock(header, Dock.Top);
        Children.Add(header);
        DockPanel.SetDock(chips, Dock.Top);
        Children.Add(chips);
        DockPanel.SetDock(side, Dock.Right);
        Children.Add(side);
        var list = new StackPanel();
        list.Children.Add(empty);
        list.Children.Add(cards);
        Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Reload();
    }

    public void Reload(string select = null)
    {
        if (select != null) selected = select;
        cache.Clear();
        Chips();
        Cards();
        Side();
    }

    void Sort(int value) { sort = value; Cards(); }

    void Chips()
    {
        chips.Children.Clear();
        var docs = manager.All.ToList();
        void Add(string key, string text, int count, bool custom = false)
        {
            var b = Ui.Button($"{text}  {count}", () => { category = key; Chips(); Cards(); });
            b.FontSize = 11;
            b.Padding = new Thickness(10, 5, 10, 5);
            if (key == category) { b.Background = Ui.Fill; b.BorderBrush = Ui.Accent; }
            if (custom) b.MouseRightButtonUp += (_, _) => Ui.Menu(b, (Ui.L("Переименовать", "Rename"), () => RenameCategory(key)), (Ui.L("Удалить категорию", "Delete category"), () => DeleteCategory(key)));
            chips.Children.Add(b);
        }
        Add(All, Ui.L("Все прицелы", "All"), docs.Count);
        Add(Fav, "★ " + Ui.L("Избранное", "Favorites"), docs.Count(d => d.Favorite));
        Add(Mine, Ui.L("Мои", "Mine"), manager.Data.Items.Count);
        foreach (var c in manager.Categories)
            Add(c, c, docs.Count(d => d.Category.Equals(c, StringComparison.OrdinalIgnoreCase)), !CrosshairLibrary.Categories.Contains(c));
        var plus = Ui.Button("+ " + Ui.L("Новая категория", "New category"), NewCategory);
        plus.Background = Brushes.Transparent;
        plus.FontSize = 11;
        plus.Padding = new Thickness(10, 5, 10, 5);
        chips.Children.Add(plus);
    }

    void Cards()
    {
        var query = search.Text.Trim();
        var docs = manager.All.Where(d => category switch
            {
                All => true,
                Fav => d.Favorite,
                Mine => !d.BuiltIn,
                _ => d.Category.Equals(category, StringComparison.OrdinalIgnoreCase)
            })
            .Where(d => d.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase));
        docs = sort switch
        {
            1 => docs.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase),
            2 => docs.OrderByDescending(d => d.Name, StringComparer.CurrentCultureIgnoreCase),
            3 => docs.OrderByDescending(d => d.Favorite),
            4 => docs.OrderBy(d => d.Category),
            _ => docs
        };
        cards.Children.Clear();
        foreach (var doc in docs)
        {
            if (!cache.TryGetValue(doc.Id, out var card)) cache[doc.Id] = card = Card(doc);
            card.BorderBrush = doc.Id == selected ? Ui.Accent : Ui.Line;
            cards.Children.Add(card);
        }
        empty.Text = cards.Children.Count == 0 ? Ui.L("Ничего не найдено.", "Nothing found.") : "";
    }

    // миниатюра: прицел по центру, крупные уменьшаются, мелкие чуть увеличены
    static FrameworkElement Preview(CrosshairDoc doc, double size, double maxZoom)
    {
        var view = new CrosshairDoc { Layers = doc.Layers };
        view.Display.Tint = doc.Display.Tint;
        var zoom = Math.Min(maxZoom, (size / 2 - 6) / CrosshairVisual.Extent(view));
        var visual = new CrosshairVisual { RenderTransform = new MatrixTransform(zoom, 0, 0, zoom, size / 2, size / 2) };
        visual.Show(view);
        var canvas = new Canvas { Width = size, Height = size, ClipToBounds = true };
        canvas.Children.Add(visual);
        return canvas;
    }

    Border Card(CrosshairDoc doc)
    {
        var grid = new Grid { Width = 122, Height = 128 };
        var picture = Preview(doc, 96, 2.5);
        picture.VerticalAlignment = VerticalAlignment.Top;
        picture.Margin = new Thickness(0, 6, 0, 0);
        grid.Children.Add(picture);
        var name = Ui.Label(doc.Name, 11);
        name.VerticalAlignment = VerticalAlignment.Bottom;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Margin = new Thickness(6, 0, 6, 8);
        name.ToolTip = $"{doc.Name} | {doc.Category}";
        grid.Children.Add(name);

        Button star = null;
        star = Ui.Button(doc.Favorite ? "★" : "☆", () =>
        {
            manager.Favorite(doc);
            star.Content = doc.Favorite ? "★" : "☆";
            Chips(); if (category == Fav || sort == 3) Cards(); Side();
        });
        var menu = Ui.Icon("\uE700", () => { }, Ui.L("Действия", "Actions"));
        menu.Click += (_, _) => Ui.Menu(menu,
            (Ui.L("Применить", "Apply"), () => { selected = doc.Id; manager.Apply(doc); Cards(); Side(); }),
            (Ui.L("Редактировать", "Edit"), () => edit(doc)),
            (Ui.L("Дублировать", "Duplicate"), () => Duplicate(doc)),
            (Ui.L("Удалить", "Delete"), () => Delete(doc)));
        foreach (var (b, side_) in new[] { (star, HorizontalAlignment.Left), (menu, HorizontalAlignment.Right) })
        {
            b.Background = Brushes.Transparent;
            b.Padding = new Thickness(5, 2, 5, 2);
            b.Margin = new Thickness(2);
            b.HorizontalAlignment = side_;
            b.VerticalAlignment = VerticalAlignment.Top;
            grid.Children.Add(b);
        }
        menu.Visibility = Visibility.Hidden;

        var scale = new ScaleTransform(1, 1);
        var card = new Border
        {
            Child = grid, Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand, RenderTransform = scale, RenderTransformOrigin = new Point(.5, .5)
        };
        void Zoom(double to)
        {
            var animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(120));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        }
        card.MouseEnter += (_, _) => { Zoom(1.035); menu.Visibility = Visibility.Visible; };
        card.MouseLeave += (_, _) => { Zoom(1); menu.Visibility = Visibility.Hidden; };
        card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { edit(doc); return; }
            selected = doc.Id;
            foreach (var (id, other) in cache) other.BorderBrush = id == selected ? Ui.Accent : Ui.Line;
            Side();
        };
        return card;
    }

    void Side()
    {
        var doc = manager.Find(selected);
        side.Visibility = doc == null ? Visibility.Collapsed : Visibility.Visible;
        if (doc == null) return;
        var stack = new StackPanel();

        var preview = new Border { Background = Ui.Field, CornerRadius = new CornerRadius(10), Height = 150 };
        void Redraw() => preview.Child = Preview(doc, 146, 4);
        Redraw();
        stack.Children.Add(preview);
        var name = Ui.Label(doc.Name, 16);
        name.FontWeight = FontWeights.SemiBold;
        name.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(name);
        var active = manager.Overlay.IsOn && manager.Data.ActiveId == doc.Id;
        stack.Children.Add(Ui.Label(active ? Ui.L("● Активный прицел", "● Active crosshair") : doc.Category, 11, active ? Ui.Accent : Ui.Muted));

        var main = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        main.Children.Add(Ui.Button(active ? Ui.L("Выключить", "Turn off") : Ui.L("Применить", "Apply"), () =>
        {
            if (active) manager.Overlay.Hide(); else manager.Apply(doc);
            Side();
        }, true));
        main.Children.Add(Ui.Button(Ui.L("Редактировать", "Edit"), () => edit(doc)));
        main.Children.Add(Ui.Button(doc.Favorite ? "★ " + Ui.L("В избранном", "Favorite") : "☆ " + Ui.L("Избранное", "Favorite"), () => { manager.Favorite(doc); Reload(); }));
        main.Children.Add(Ui.Button(Ui.L("Удалить", "Delete"), () => Delete(doc)));
        stack.Children.Add(main);

        stack.Children.Add(Ui.Head(Ui.L("Быстрые настройки", "Quick settings")));
        var d = doc.Display;
        void Changed() { manager.SaveDisplay(doc); }
        NumberField Field(double value, double min, double max, string unit, Action<double> set) =>
            new(value, min, max, 1, unit, v => { set(v); Changed(); });
        stack.Children.Add(Ui.Row(Ui.L("Масштаб", "Scale"), Field(d.Scale * 100, 25, 500, "%", v => d.Scale = v / 100)));
        stack.Children.Add(Ui.Row(Ui.L("Непрозрачность", "Opacity"), Field(d.Opacity * 100, 0, 100, "%", v => d.Opacity = v / 100)));
        stack.Children.Add(Ui.Row(Ui.L("Маска цвета", "Color mask"), ColorPicker.Swatch(d.Tint, hex => { d.Tint = hex; Changed(); Redraw(); })));
        stack.Children.Add(Ui.Row(Ui.L("Смещение X", "Offset X"), Field(d.OffsetX, -500, 500, "px", v => d.OffsetX = (int)v)));
        stack.Children.Add(Ui.Row(Ui.L("Смещение Y", "Offset Y"), Field(d.OffsetY, -500, 500, "px", v => d.OffsetY = (int)v)));
        stack.Children.Add(Ui.Switch(Ui.L("Смещение на полпикселя", "Half-pixel offset"), d.HalfPixel, v => { d.HalfPixel = v; Changed(); }));

        stack.Children.Add(Ui.Head(Ui.L("Клавиша включения прицела", "Toggle hotkey")));
        stack.Children.Add(hotkey());

        stack.Children.Add(Ui.Head(Ui.L("Действия", "Actions")));
        var more = new WrapPanel();
        more.Children.Add(Ui.Button(Ui.L("Дублировать", "Duplicate"), () => Duplicate(doc)));
        if (!doc.BuiltIn)
        {
            more.Children.Add(Ui.Button(Ui.L("Переименовать", "Rename"), () =>
            {
                if (Ui.Ask(Ui.L("Новое название", "New name"), doc.Name) is not { } value) return;
                doc.Name = value; manager.Save(); Reload();
            }));
            Button move = null;
            move = Ui.Button(Ui.L("Категория ▾", "Category ▾"), () => Ui.Menu(move,
                manager.Categories.Select(c => (c, (Action)(() => { doc.Category = c; manager.Save(); Reload(); }))).ToArray()));
            more.Children.Add(move);
        }
        more.Children.Add(Ui.Button(Ui.L("Экспорт JSON", "Export JSON"), () => Export(doc, "json")));
        more.Children.Add(Ui.Button(Ui.L("Экспорт PNG", "Export PNG"), () => Export(doc, "png")));
        stack.Children.Add(more);

        side.Child = Ui.Card(new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 6, 0) });
    }

    // обновить панель после включения/выключения горячей клавишей
    public void RefreshState() => Side();

    void Guard(Action action)
    {
        try { action(); }
        catch (Exception e) { MessageBox.Show(e.Message, "SLIPI CONTROL", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    static bool Confirm(string text) => MessageBox.Show(text, "SLIPI CONTROL", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    void New()
    {
        var doc = new CrosshairDoc { Name = Ui.L("Мой прицел ", "My crosshair ") + (manager.Data.Items.Count + 1) };
        if (category[0] != '*') doc.Category = category;
        doc.Layers.Add(CrosshairLayer.Create(LayerType.Cross));
        edit(doc);
    }

    void Duplicate(CrosshairDoc doc)
    {
        var copy = manager.Copy(doc, doc.Name + Ui.L(" (копия)", " (copy)"));
        manager.Store(copy);
        Reload(copy.Id);
    }

    void Delete(CrosshairDoc doc)
    {
        if (!Confirm(Ui.L($"Удалить прицел «{doc.Name}»?", $"Delete “{doc.Name}”?"))) return;
        manager.Delete(doc);
        Reload();
    }

    void RestoreBuiltins()
    {
        if (manager.Data.Hidden.Count == 0 || !Confirm(Ui.L("Вернуть удалённые встроенные прицелы?", "Restore removed built-in crosshairs?"))) return;
        manager.RestoreBuiltins();
        Reload();
    }

    void NewCategory()
    {
        if (Ui.Ask(Ui.L("Название категории", "Category name")) is not { } name || name.StartsWith('*')) return;
        if (!manager.Categories.Contains(name, StringComparer.OrdinalIgnoreCase)) manager.Data.Categories.Add(name);
        manager.Save();
        Reload();
    }

    void RenameCategory(string old)
    {
        if (Ui.Ask(Ui.L("Новое название категории", "New category name"), old) is not { } name || name.StartsWith('*')) return;
        manager.Data.Categories.Remove(old);
        if (!manager.Categories.Contains(name)) manager.Data.Categories.Add(name);
        foreach (var item in manager.Data.Items.Where(x => x.Category == old)) item.Category = name;
        category = name;
        manager.Save();
        Reload();
    }

    void DeleteCategory(string name)
    {
        if (!Confirm(Ui.L($"Удалить категорию «{name}»? Прицелы перейдут в Cross.", $"Delete category “{name}”? Items move to Cross."))) return;
        manager.Data.Categories.Remove(name);
        foreach (var item in manager.Data.Items.Where(x => x.Category == name)) item.Category = "Cross";
        category = All;
        manager.Save();
        Reload();
    }

    void Import() => Guard(() =>
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON|*.json", Multiselect = true };
        if (dialog.ShowDialog() != true) return;
        var count = 0;
        foreach (var file in dialog.FileNames) count += manager.Import(file);
        category = Mine;
        Reload();
        MessageBox.Show(Ui.L($"Импортировано прицелов: {count}", $"Imported: {count}"), "SLIPI CONTROL");
    });

    void Export(CrosshairDoc doc, string type) => Guard(() =>
    {
        var safe = string.Concat(doc.Name.Split(System.IO.Path.GetInvalidFileNameChars()));
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = $"{type.ToUpperInvariant()}|*.{type}", FileName = safe + "." + type };
        if (dialog.ShowDialog() != true) return;
        if (type == "png") CrosshairVisual.ExportPng(doc, dialog.FileName);
        else CrosshairStore.Write(dialog.FileName, System.Text.Json.JsonSerializer.Serialize(doc, CrosshairStore.Json));
    });

    void Backup() => Guard(() =>
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "JSON|*.json", FileName = $"slipi-crosshairs-{DateTime.Now:yyyy-MM-dd}.json" };
        if (dialog.ShowDialog() == true) manager.Backup(dialog.FileName);
    });

    void Restore() => Guard(() =>
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON|*.json" };
        if (dialog.ShowDialog() != true || !Confirm(Ui.L("Заменить текущую библиотеку копией? Текущая будет сохранена в папке программы.", "Replace the library with this backup? The current one is saved first."))) return;
        manager.Restore(dialog.FileName);
        category = All;
        Reload();
    });
}
