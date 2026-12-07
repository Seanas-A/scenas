using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DisplayScenes.Core;
using DisplayScenes.Core.Audio;
using DisplayScenes.Core.Display;
using DisplayScenes.Core.DisplayRegistry;
using DisplayScenes.Core.Layout;
using DisplayScenes.Core.Models;
using DisplayScenes.Core.Storage;
using Microsoft.Win32;

namespace DisplayScenes.App;

/// <summary>
/// Fenêtre de gestion : cartes de scènes, éditeur avec canevas de positionnement par glisser-
/// déposer, page des écrans connus. Les écrans sont résolus par le registre (DisplayScenes.Core.
/// DisplayRegistry), jamais par motif de nom codé en dur : l'app ne connaît aucun écran précis à
/// l'avance, elle affiche ce que le registre contient.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly string[] Palette =
        { "#6D8BFF", "#A78BFA", "#FB7185", "#F97316", "#FBBF24", "#4ADE80", "#2DD4BF", "#38BDF8" };

    private static readonly string[] IconSet =
        { "", "", "", "", "", "", "", "" };

    private List<Scene> _scenes = new();
    private List<DisplayStatus> _displayStatuses = new();
    // Un seul scan matériel par rendu/ouverture, réutilisé pour toute la boucle de cartes et tout
    // l'éditeur (y compris chaque MouseMove d'un glisser) au lieu d'en refaire un par carte/écran.
    private SceneEngine.DisplaySnapshot? _snapshot;
    private AppSettings _settings = new();
    private string? _activeId;
    private SceneEngine.PreviousState? _undo;
    private string _page = "scenes";

    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(2800) };
    private readonly DispatcherTimer _confirmTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _remaining;

    private EditorState? _ed;
    private bool _edSync;

    /// <summary>Dernière liste connue des sorties audio. La demander à Windows prend plusieurs
    /// secondes (mesuré : environ 3,5 s) : elle n'est donc jamais lue depuis le fil de l'interface,
    /// toujours en arrière-plan (<see cref="RefreshAudioNames"/>).</summary>
    private IReadOnlyList<string> _audioNames = Array.Empty<string>();
    private bool _audioNamesLoading;

    public MainWindow(bool openOnSettings = false)
    {
        InitializeComponent();

        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Toast.Visibility = Visibility.Collapsed; };
        _confirmTimer.Tick += (_, _) =>
        {
            _remaining--;
            if (_remaining <= 0) UndoScene();
            else SetConfirmText();
        };

        WireEvents();
        LoadState();
        RefreshAll();
        RefreshAudioNames(); // prête avant la première ouverture de l'éditeur, sans rien bloquer
        ShowPage(openOnSettings ? "settings" : "scenes");

        if (SceneStore.LastMigrationNotices.Count > 0)
            ShowToast($"Migration vers le nouveau format : {SceneStore.LastMigrationNotices.Count} annonce(s), voir la page Écrans.");
    }

    // ============================================================== chargement / thème

    private void LoadState()
    {
        _scenes = SceneStore.Load();
        _settings = SettingsStore.Load();
        ApplyTheme(_settings.Theme);

        SetAutostart.IsChecked = _settings.StartWithWindows;
        SetTray.IsChecked = _settings.MinimizeToTray;
        SetConfirm.IsChecked = _settings.ConfirmRiskyScenes;
        SetHotkeys.IsChecked = _settings.HotkeysEnabled;

        (_settings.Theme switch { "light" => ThemeLight, "dark" => ThemeDark, _ => ThemeSys }).IsChecked = true;
        (_settings.ConfirmDelaySeconds switch { 10 => Delay10, 30 => Delay30, _ => Delay15 }).IsChecked = true;
    }

    private void ApplyTheme(string name)
    {
        var effective = name == "system" ? SystemThemeIsDark() : name == "dark";
        var uri = new Uri(effective ? "ui/Theme.Dark.xaml" : "ui/Theme.Light.xaml", UriKind.Relative);
        Resources.MergedDictionaries[0] = new ResourceDictionary { Source = uri };
    }

    private static bool SystemThemeIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return true; }
    }

    // ============================================================== pages / en-tête

    private void ShowPage(string name)
    {
        _page = name;
        PageScenes.Visibility = name == "scenes" ? Visibility.Visible : Visibility.Collapsed;
        PageScreens.Visibility = name == "screens" ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = name == "settings" ? Visibility.Visible : Visibility.Collapsed;
        BtnNew.Visibility = name == "scenes" ? Visibility.Visible : Visibility.Collapsed;
        NavScenes.IsChecked = name == "scenes";
        NavScreens.IsChecked = name == "screens";
        NavSettings.IsChecked = name == "settings";
        UpdateHeader();
    }

    private void UpdateHeader()
    {
        var active = _scenes.FirstOrDefault(s => s.Id == _activeId);
        switch (_page)
        {
            case "scenes":
                PageTitle.Text = "Scènes";
                if (active is not null)
                {
                    var n = active.OnEntryIds.Count();
                    var audio = string.IsNullOrEmpty(active.AudioNamePattern) ? "" : $" · Audio {active.AudioNamePattern}";
                    PageSub.Text = $"Scène active : {active.Name} · {n} écran{(n > 1 ? "s" : "")} allumé{(n > 1 ? "s" : "")}{audio}";
                    PageDot.Visibility = Visibility.Visible;
                }
                else
                {
                    PageSub.Text = "Aucune scène active (configuration personnalisée)";
                    PageDot.Visibility = Visibility.Collapsed;
                }
                break;
            case "screens":
                PageTitle.Text = "Écrans connus";
                PageSub.Text = $"{_displayStatuses.Count} écran(s) dans le registre, {_displayStatuses.Count(s => s.IsConnectedNow)} connecté(s)";
                PageDot.Visibility = Visibility.Collapsed;
                break;
            case "settings":
                PageTitle.Text = "Réglages";
                PageSub.Text = "Préférences de l'application";
                PageDot.Visibility = Visibility.Collapsed;
                break;
        }
    }

    private void RefreshAll()
    {
        _snapshot = SceneEngine.Snapshot();
        _displayStatuses = _snapshot.Statuses.ToList();
        _activeId = SceneEngine.DetectActive(_scenes, _snapshot)?.Id;
        UpdateHeader();
        RenderCards();
        RenderScreens();
    }

    private DisplayStatus? StatusFor(string entryId) => _displayStatuses.FirstOrDefault(s => s.Entry.Id == entryId);

    private string LabelFor(string entryId) => StatusFor(entryId)?.Entry.DisplayLabel ?? entryId;

    // ============================================================== scènes : cartes

    private void RenderCards()
    {
        Cards.Children.Clear();
        foreach (var scene in _scenes)
            Cards.Children.Add(BuildCard(scene));
        Cards.Children.Add(BuildNewCard());
    }

    private Border BuildCard(Scene scene)
    {
        var active = scene.Id == _activeId;
        var color = (Color)ColorConverter.ConvertFromString(scene.ColorHex)!;
        var brush = new SolidColorBrush(color);
        var missing = scene.Displays.Where(d => d.On).Where(d => StatusFor(d.DisplayRegistryEntryId)?.IsConnectedNow != true).ToList();

        var card = new Border
        {
            Style = (Style)FindResource("CardHover"),
            Width = 312,
            Margin = new Thickness(0, 0, 16, 16),
            BorderThickness = new Thickness(active ? 2 : 1),
            BorderBrush = active ? brush : (Brush)FindResource("Border"),
        };

        var body = new StackPanel { Margin = new Thickness(16, 14, 16, 16) };

        // -- en-tête : icône, nom, résumé, menu d'actions (un seul point d'entrée, pas 3 icônes)
        var header = new DockPanel();
        var iconBadge = new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(0x30, color.R, color.G, color.B)),
        };
        iconBadge.Child = new TextBlock
        {
            Text = scene.IconGlyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 17,
            Foreground = brush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(iconBadge, Dock.Left);
        header.Children.Add(iconBadge);

        var menuBtn = new Button { Style = (Style)FindResource("BtnIcon"), Content = "", VerticalAlignment = VerticalAlignment.Top, ToolTip = "Actions" };
        var cardMenu = new ContextMenu();
        var editItem = new MenuItem { Header = "Modifier" };
        editItem.Click += (_, _) => OpenEditor(scene.Id);
        var dupItem = new MenuItem { Header = "Dupliquer" };
        dupItem.Click += (_, _) => DuplicateSceneById(scene.Id);
        var delItem = new MenuItem { Header = "Supprimer" };
        delItem.Click += (_, _) => DeleteSceneById(scene.Id);
        cardMenu.Items.Add(editItem);
        cardMenu.Items.Add(dupItem);
        cardMenu.Items.Add(new Separator());
        cardMenu.Items.Add(delItem);
        menuBtn.Click += (_, e) => { e.Handled = true; menuBtn.ContextMenu = cardMenu; cardMenu.IsOpen = true; };
        DockPanel.SetDock(menuBtn, Dock.Right);
        header.Children.Add(menuBtn);

        var titleBox = new StackPanel { Margin = new Thickness(11, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        titleBox.Children.Add(new TextBlock { Text = scene.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var summary = string.Join(" + ", scene.Displays.Where(d => d.On).Select(d => Short(LabelFor(d.DisplayRegistryEntryId))));
        titleBox.Children.Add(new TextBlock { Text = summary, FontSize = 12, Foreground = (Brush)FindResource("TextDim"), TextTrimming = TextTrimming.CharacterEllipsis });
        header.Children.Add(titleBox);

        body.Children.Add(header);

        // -- aperçu de la disposition réelle (tailles/positions relatives, pas juste gauche/droite)
        var preview = new Canvas { ClipToBounds = true, Height = 104, Margin = new Thickness(0, 12, 0, 0) };
        body.Children.Add(preview);
        SizeChangedEventHandler onSized = null!;
        onSized = (_, _) => { DrawPreview(preview, scene, preview.ActualWidth, preview.ActualHeight, interactive: false); preview.SizeChanged -= onSized; };
        preview.SizeChanged += onSized;
        Dispatcher.BeginInvoke(() => DrawPreview(preview, scene, Math.Max(preview.ActualWidth, 260), preview.Height, interactive: false), DispatcherPriority.Loaded);

        // -- le mode de chaque écran allumé : ce que la scène demande, « automatique » résolu
        var modeLines = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var placement in scene.Displays.Where(d => d.On))
        {
            var mode = SceneLayout.ModeOf(placement, StatusFor(placement.DisplayRegistryEntryId));
            var modeText = new TextBlock
            {
                Text = mode is null ? "—" : $"{mode.Size} · {mode.RefreshRateHz} Hz",
                FontSize = 11.5, Foreground = (Brush)FindResource("TextDim"), Margin = new Thickness(8, 0, 0, 0),
            };
            DockPanel.SetDock(modeText, Dock.Right);

            var modeLine = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
            modeLine.Children.Add(modeText);
            modeLine.Children.Add(new TextBlock { Text = LabelFor(placement.DisplayRegistryEntryId), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis });
            modeLines.Children.Add(modeLine);
        }
        body.Children.Add(modeLines);

        // -- écran(s) manquant(s) : correctif rapide sans ouvrir l'éditeur
        if (missing.Count > 0)
        {
            var fixRow = new Button { Style = (Style)FindResource("BtnGhost"), Padding = new Thickness(8, 4, 8, 4), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            fixRow.Content = " " + missing.Count + " écran(s) non détecté(s) — réassigner";
            var fixMenu = new ContextMenu();
            foreach (var placement in missing)
            {
                var item = new MenuItem { Header = "« " + placement.DisplayRegistryEntryId + " » est en fait..." };
                var candidates = _displayStatuses.Where(s => s.IsConnectedNow && scene.Displays.All(d => d.DisplayRegistryEntryId != s.Entry.Id)).ToList();
                if (candidates.Count == 0)
                    item.Items.Add(new MenuItem { Header = "(aucun écran connecté disponible)", IsEnabled = false });
                foreach (var candidate in candidates)
                {
                    var sub = new MenuItem { Header = candidate.Entry.DisplayLabel };
                    sub.Click += (_, _) => { placement.DisplayRegistryEntryId = candidate.Entry.Id; SceneStore.Save(_scenes); RefreshAll(); ShowToast("Écran réassigné"); };
                    item.Items.Add(sub);
                }
                fixMenu.Items.Add(item);
            }
            fixRow.Click += (_, _) => { fixRow.ContextMenu = fixMenu; fixMenu.IsOpen = true; };
            body.Children.Add(fixRow);
        }
        else if (SceneEngine.IsDisconnectedFromCurrent(scene, _snapshot!))
        {
            body.Children.Add(new TextBlock
            {
                Text = "Aucun écran en commun avec l'actuel", FontSize = 11.5, Foreground = (Brush)FindResource("Warn"),
                Margin = new Thickness(0, 8, 0, 0),
            });
        }

        // -- puces (audio, raccourci)
        var chips = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        if (!string.IsNullOrEmpty(scene.AudioNamePattern))
            chips.Children.Add(BuildChip("", ShortAudio(scene.AudioNamePattern)));
        chips.Children.Add(BuildChip("", string.IsNullOrEmpty(scene.Hotkey) ? "Aucun raccourci" : scene.Hotkey, string.IsNullOrEmpty(scene.Hotkey)));
        body.Children.Add(chips);

        // -- action principale : pleine largeur, etat clair
        if (active)
        {
            var activeBadge = new Border
            {
                Background = (Brush)FindResource("Field"), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(0, 9, 0, 9), Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            var activeText = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12.5, FontWeight = FontWeights.SemiBold };
            activeText.Inlines.Add(new Run("●  ") { Foreground = (Brush)FindResource("Ok") });
            activeText.Inlines.Add(new Run("Scène active"));
            activeBadge.Child = activeText;
            body.Children.Add(activeBadge);
        }
        else
        {
            var applyBtn = new Button
            {
                Style = (Style)FindResource("BtnPrimary"), Content = "Appliquer", FontSize = 12.5,
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0),
            };
            applyBtn.Click += (_, e) => { e.Handled = true; ApplySceneById(scene.Id); };
            body.Children.Add(applyBtn);
        }

        card.Child = body;
        return card;
    }
    private Border BuildChip(string glyph, string text, bool dim = false)
    {
        var chip = new Border
        {
            Background = (Brush)FindResource("Field"), BorderBrush = (Brush)FindResource("Border"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 3, 9, 3), Margin = new Thickness(0, 0, 6, 6),
        };
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        if (!string.IsNullOrEmpty(glyph))
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 11, Foreground = (Brush)FindResource("TextDim"), Margin = new Thickness(0, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = text, FontSize = 11.5, Foreground = (Brush)FindResource(dim ? "TextDim" : "Text") });
        chip.Child = sp;
        return chip;
    }

    private Border BuildNewCard()
    {
        var card = new Border
        {
            Width = 304, Height = 252, Margin = new Thickness(0, 0, 16, 16), CornerRadius = new CornerRadius(16),
            Cursor = Cursors.Hand, Background = Brushes.Transparent,
        };
        var grid = new Grid();
        grid.Children.Add(new Rectangle
        {
            RadiusX = 16, RadiusY = 16, Stroke = (Brush)FindResource("Border"), StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 4, 4 },
        });
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 22, Foreground = (Brush)FindResource("TextDim"), HorizontalAlignment = HorizontalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = "Nouvelle scène", Foreground = (Brush)FindResource("TextDim"), Margin = new Thickness(0, 8, 0, 0) });
        grid.Children.Add(sp);
        card.Child = grid;
        card.MouseLeftButtonUp += (_, _) => OpenEditor(null);
        return card;
    }

    // ============================================================== aperçu / canevas de positionnement

    /// <summary>Distance, en pixels du dessin, en dessous de laquelle un écran tenu s'aligne sur
    /// un bord ou le milieu d'un autre pendant le glisser.</summary>
    private const double AlignmentReach = 10;

    /// <summary>Dessine la disposition d'une scène : ses écrans allumés, tailles et positions à
    /// l'échelle. Le dessin n'est qu'une vue : toutes les positions sont en pixels réels
    /// (<see cref="SceneLayout"/>), et toute la géométrie est celle de <see cref="LayoutSolver"/>.
    /// interactive=true (canevas de l'éditeur) ajoute le glisser-déposer ; interactive=false
    /// (carte) est en lecture seule.</summary>
    private void DrawPreview(Canvas canvas, Scene scene, double cw, double ch, bool interactive)
    {
        canvas.Children.Clear();
        var layout = SceneLayout.ActiveRects(scene.Displays, StatusFor);
        if (layout.Count == 0) return;

        var view = PreviewView.Fit(layout, cw, ch);
        var color = (Color)ColorConverter.ConvertFromString(scene.ColorHex)!;
        var primaryId = scene.PrimaryEntryId;

        var visuals = new Dictionary<string, ScreenVisual>();
        foreach (var screen in layout)
        {
            var visual = new ScreenVisual(
                view, screen, Short(LabelFor(screen.Id)), new SolidColorBrush(color) { Opacity = 0.92 },
                (Brush)FindResource("Text"), isPrimary: screen.Id == primaryId);
            visual.AddTo(canvas);
            visual.MoveTo(screen);
            visuals[screen.Id] = visual;
        }

        if (!interactive) return;

        // Contour en pointillé : là où l'écran tenu se posera si on le lâche maintenant.
        var landingOutline = new Rectangle
        {
            RadiusX = 9, RadiusY = 9, Fill = Brushes.Transparent, Stroke = (Brush)FindResource("Text"),
            StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 },
            IsHitTestVisible = false, Visibility = Visibility.Collapsed,
        };
        canvas.Children.Add(landingOutline);

        foreach (var screen in layout)
        {
            var visual = visuals[screen.Id];
            var others = layout.Where(s => s.Id != screen.Id).ToArray();
            System.Windows.Point? grabbedAt = null;
            var landing = layout;

            visual.Body.Cursor = Cursors.SizeAll;

            visual.Body.MouseLeftButtonDown += (_, e) =>
            {
                grabbedAt = e.GetPosition(canvas);
                landing = layout;
                visual.BringToFront();
                visual.Body.CaptureMouse();
                e.Handled = true;
            };

            // Pendant le glisser : l'écran suit la main librement, s'aligne quand il passe près
            // d'un repère, les autres montrent déjà la place qu'ils lui feront, et le contour
            // montre où il se posera. Tout est recalculé depuis la disposition d'avant le geste.
            visual.Body.MouseMove += (_, e) =>
            {
                if (grabbedAt is not { } start) return;

                var hand = e.GetPosition(canvas);
                var raw = screen.Translate(view.ToRealOffset(hand.X - start.X, hand.Y - start.Y));
                var held = AlignmentGuides.Snap(raw, others, view.ToRealLength(AlignmentReach));
                landing = LayoutSolver.Drop(layout, held);

                foreach (var other in landing.Where(s => s.Id != screen.Id)) visuals[other.Id].MoveTo(other);
                visual.MoveTo(held);

                var target = landing.First(s => s.Id == screen.Id);
                view.Place(landingOutline, target);
                Panel.SetZIndex(landingOutline, 20);
                landingOutline.Visibility = target == held ? Visibility.Collapsed : Visibility.Visible;
            };

            visual.Body.MouseLeftButtonUp += (_, _) =>
            {
                if (grabbedAt is null) return;
                grabbedAt = null;
                visual.Body.ReleaseMouseCapture();

                SceneLayout.Write(scene.Displays, landing);
                DrawPreview(canvas, scene, cw, ch, interactive: true);
                SyncEdPreviewWarning();
            };

            // Capture perdue en plein geste (changement de fenêtre...) : on revient à l'état d'avant.
            visual.Body.LostMouseCapture += (_, _) =>
            {
                if (grabbedAt is null) return;
                grabbedAt = null;
                DrawPreview(canvas, scene, cw, ch, interactive: true);
            };
        }
    }

    /// <summary>Le passage des pixels réels aux pixels du dessin, pour une disposition donnée :
    /// elle est centrée dans la zone et occupe au plus 90 % de sa largeur et de sa hauteur.</summary>
    private readonly record struct PreviewView(double Scale, double OriginX, double OriginY)
    {
        /// <summary>Espace laissé entre deux écrans voisins, purement visuel.</summary>
        private const double Gap = 3;

        public static PreviewView Fit(IReadOnlyList<ScreenRect> layout, double width, double height)
        {
            var left = layout.Min(s => s.X);
            var top = layout.Min(s => s.Y);
            var totalWidth = Math.Max(1, layout.Max(s => s.Right) - left);
            var totalHeight = Math.Max(1, layout.Max(s => s.Bottom) - top);
            var scale = Math.Min(width / totalWidth, height / totalHeight) * 0.9;

            return new PreviewView(
                scale,
                OriginX: (width - totalWidth * scale) / 2 - left * scale,
                OriginY: (height - totalHeight * scale) / 2 - top * scale);
        }

        public double Width(ScreenRect screen) => Math.Max(screen.Width * Scale - Gap, 4);
        public double Height(ScreenRect screen) => Math.Max(screen.Height * Scale - Gap, 4);
        public double Left(ScreenRect screen) => screen.X * Scale + OriginX + Gap / 2;
        public double Top(ScreenRect screen) => screen.Y * Scale + OriginY + Gap / 2;

        public void Place(FrameworkElement element, ScreenRect screen)
        {
            element.Width = Width(screen);
            element.Height = Height(screen);
            Canvas.SetLeft(element, Left(screen));
            Canvas.SetTop(element, Top(screen));
        }

        public Offset ToRealOffset(double canvasX, double canvasY) =>
            new((int)Math.Round(canvasX / Scale), (int)Math.Round(canvasY / Scale));

        public int ToRealLength(double canvasLength) => (int)Math.Round(canvasLength / Scale);
    }

    /// <summary>Les éléments dessinés pour un écran : son rectangle, son nom, et le trait qui
    /// marque l'écran principal. Ils se déplacent ensemble.</summary>
    private sealed class ScreenVisual
    {
        private readonly PreviewView _view;
        private readonly TextBlock _label;
        private readonly Rectangle? _primaryMark;

        public ScreenVisual(PreviewView view, ScreenRect screen, string name, Brush fill, Brush text, bool isPrimary)
        {
            _view = view;
            Body = new Rectangle { RadiusX = 9, RadiusY = 9, Fill = fill, Stroke = fill };
            _label = new TextBlock
            {
                Text = name, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Width = view.Width(screen),
                TextAlignment = TextAlignment.Center, Foreground = text, IsHitTestVisible = false,
            };
            if (isPrimary)
                _primaryMark = new Rectangle
                {
                    Width = view.Width(screen) * 0.6, Height = 3, RadiusX = 1.5, RadiusY = 1.5,
                    Fill = text, Opacity = 0.55, IsHitTestVisible = false,
                };
        }

        public Rectangle Body { get; }

        public void AddTo(Canvas canvas)
        {
            canvas.Children.Add(Body);
            canvas.Children.Add(_label);
            if (_primaryMark is not null) canvas.Children.Add(_primaryMark);
        }

        public void MoveTo(ScreenRect screen)
        {
            _view.Place(Body, screen);
            var left = _view.Left(screen);
            var top = _view.Top(screen);
            var height = _view.Height(screen);

            Canvas.SetLeft(_label, left);
            Canvas.SetTop(_label, top + height / 2 - 8);
            if (_primaryMark is null) return;
            Canvas.SetLeft(_primaryMark, left + _view.Width(screen) * 0.2);
            Canvas.SetTop(_primaryMark, top + height - 7);
        }

        public void BringToFront()
        {
            Panel.SetZIndex(Body, 10);
            Panel.SetZIndex(_label, 11);
            if (_primaryMark is not null) Panel.SetZIndex(_primaryMark, 11);
        }
    }

    // ============================================================== application d'une scène

    private void ApplySceneById(string id)
    {
        var scene = _scenes.FirstOrDefault(s => s.Id == id);
        if (scene is null) return;
        if (id == _activeId) { ShowToast($"« {scene.Name} » est déjà active"); return; }

        HideConfirm();

        SceneEngine.AppliedScene applied;
        try
        {
            applied = SceneEngine.Apply(scene);
        }
        catch (DisplaySceneException ex)
        {
            ShowToast($"Échec : {ex.Message}");
            return;
        }
        catch (Exception ex)
        {
            ShowToast($"Erreur inattendue : {ex.Message}");
            return;
        }

        _undo = applied.Before;
        RefreshAll();

        if (_settings.ConfirmRiskyScenes && applied.NeedsConfirmation)
            ShowConfirm();
        else
            ShowToast(applied.Notices.Count > 0 ? $"Scène « {scene.Name} » appliquée — {string.Join(" ", applied.Notices)}" : $"Scène « {scene.Name} » appliquée");
    }

    private void SetConfirmText()
    {
        ConfirmText.Text = $"Retour automatique à la configuration précédente dans {_remaining} s";
    }

    private void ShowConfirm()
    {
        _remaining = _settings.ConfirmDelaySeconds;
        SetConfirmText();
        ConfirmBar.Visibility = Visibility.Visible;
        _confirmTimer.Stop();
        _confirmTimer.Start();
    }

    private void HideConfirm()
    {
        _confirmTimer.Stop();
        ConfirmBar.Visibility = Visibility.Collapsed;
    }

    private void UndoScene()
    {
        HideConfirm();
        var before = _undo;
        _undo = null;
        if (before is null) return;

        try
        {
            SceneEngine.Restore(before);
        }
        catch (Exception ex)
        {
            RefreshAll();
            ShowToast($"Retour impossible : {ex.Message}");
            return;
        }
        RefreshAll();
        ShowToast("Configuration précédente restaurée");
    }

    private void DuplicateSceneById(string id)
    {
        var scene = _scenes.FirstOrDefault(s => s.Id == id);
        if (scene is null) return;
        var copy = new Scene
        {
            Name = scene.Name + " (copie)", ColorHex = scene.ColorHex, IconGlyph = scene.IconGlyph,
            Hotkey = "", AudioNamePattern = scene.AudioNamePattern, DisableWatchdog = scene.DisableWatchdog,
            Displays = scene.Displays.Select(d => new DisplayPlacement
            {
                DisplayRegistryEntryId = d.DisplayRegistryEntryId, On = d.On, Primary = d.Primary,
                PositionX = d.PositionX, PositionY = d.PositionY,
                ResolutionWidth = d.ResolutionWidth, ResolutionHeight = d.ResolutionHeight, RefreshRateHz = d.RefreshRateHz,
            }).ToList(),
        };
        _scenes.Insert(_scenes.IndexOf(scene) + 1, copy);
        SceneStore.Save(_scenes);
        RefreshAll();
        ShowToast("Scène dupliquée (sans raccourci clavier)");
    }

    private void DeleteSceneById(string id)
    {
        var scene = _scenes.FirstOrDefault(s => s.Id == id);
        if (scene is null) return;
        if (MessageBox.Show($"Supprimer la scène « {scene.Name} » ?", "Confirmer",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _scenes.Remove(scene);
        SceneStore.Save(_scenes);
        if (_activeId == id) { _activeId = null; HideConfirm(); }
        RefreshAll();
        ShowToast($"Scène « {scene.Name} » supprimée");
    }

    // ============================================================== page Écrans

    private void RenderScreens()
    {
        ScreenCards.Children.Clear();
        foreach (var status in _displayStatuses)
            ScreenCards.Children.Add(BuildScreenCard(status));
    }

    private Border BuildScreenCard(DisplayStatus status)
    {
        var card = new Border { Style = (Style)FindResource("Card"), Width = 350, Margin = new Thickness(0, 0, 16, 16), Padding = new Thickness(18) };
        var stack = new StackPanel();

        var header = new DockPanel();
        var connected = status.IsConnectedNow;
        var statusBg = status.IsActiveNow ? new SolidColorBrush(Color.FromArgb(0x26, 0x4A, 0xDE, 0x80)) : (Brush)FindResource("Field");
        var statusBadge = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 3, 9, 3), Background = statusBg, VerticalAlignment = VerticalAlignment.Top };
        statusBadge.Child = new TextBlock { Text = status.IsActiveNow ? "Allumé" : (connected ? "Éteint" : "Non connecté"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource(status.IsActiveNow ? "Ok" : "TextDim") };
        DockPanel.SetDock(statusBadge, Dock.Right);
        header.Children.Add(statusBadge);

        var iconBadge = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(11), Background = (Brush)FindResource("AccentSoft") };
        iconBadge.Child = new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 18, Foreground = (Brush)FindResource("Accent"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(iconBadge, Dock.Left);
        header.Children.Add(iconBadge);

        var titles = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var nameRow = new TextBox
        {
            Text = status.Entry.DisplayLabel, FontSize = 15, FontWeight = FontWeights.SemiBold,
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0),
            ToolTip = "Nom affiché (clique pour renommer)",
        };
        nameRow.LostFocus += (_, _) =>
        {
            var label = nameRow.Text.Trim();
            status.Entry.Label = label == status.Entry.EdidFriendlyName || label.Length == 0 ? null : label;
            DisplayRegistryStore.Save(_displayStatuses.Select(s => s.Entry).ToList());
        };
        titles.Children.Add(nameRow);
        titles.Children.Add(new TextBlock { Text = status.Entry.EdidFriendlyName, FontSize = 11.5, Foreground = (Brush)FindResource("TextDim") });
        header.Children.Add(titles);
        stack.Children.Add(header);

        stack.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("Border"), Margin = new Thickness(0, 14, 0, 14) });
        var mode = status.CurrentResolutionWidth is { } w && status.CurrentResolutionHeight is { } h && status.CurrentRefreshRateHz is { } hz
            ? $"{w} × {h} @ {hz:0.#} Hz" : "—";
        stack.Children.Add(InfoRow("Mode actuel", mode));
        stack.Children.Add(InfoRow("Rôle", status.IsActiveNow ? (status.IsPrimaryNow ? "Écran principal" : "Secondaire") : "—"));

        var riskRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        riskRow.Children.Add(new TextBlock { Text = "Écran à risque (confirmation à la bascule)", Foreground = (Brush)FindResource("TextDim"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        var riskBox = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = status.Entry.IsRisky, HorizontalAlignment = HorizontalAlignment.Right };
        riskBox.Checked += (_, _) => { status.Entry.IsRisky = true; DisplayRegistryStore.Save(_displayStatuses.Select(s => s.Entry).ToList()); };
        riskBox.Unchecked += (_, _) => { status.Entry.IsRisky = false; DisplayRegistryStore.Save(_displayStatuses.Select(s => s.Entry).ToList()); };
        riskRow.Children.Add(riskBox);
        stack.Children.Add(riskRow);

        card.Child = stack;
        return card;
    }

    private Grid InfoRow(string label, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.Children.Add(new TextBlock { Text = label, Foreground = (Brush)FindResource("TextDim") });
        grid.Children.Add(new TextBlock { Text = value, HorizontalAlignment = HorizontalAlignment.Right, FontWeight = FontWeights.SemiBold });
        return grid;
    }

    // ============================================================== éditeur

    private sealed class EditorState
    {
        public string? Id;
        public bool IsNew;
        public string Name = "Nouvelle scène";
        public string Color = Palette[0];
        public string Icon = IconSet[0];
        public string Hotkey = "";
        public string AudioPattern = "";
        public bool DisableWatchdog;
        public List<DisplayPlacement> Displays = new();
    }

    private void OpenEditor(string? id)
    {
        var isNew = id is null;

        if (isNew)
        {
            _ed = new EditorState
            {
                IsNew = true,
                Displays = _displayStatuses.Select((s, i) => new DisplayPlacement
                {
                    DisplayRegistryEntryId = s.Entry.Id, On = s.IsActiveNow, Primary = s.IsPrimaryNow,
                    PositionX = s.CurrentPositionX, PositionY = s.CurrentPositionY,
                }).ToList(),
            };
            if (!_ed.Displays.Any(d => d.Primary) && _ed.Displays.Any(d => d.On))
                _ed.Displays.First(d => d.On).Primary = true;
        }
        else
        {
            var scene = _scenes.First(s => s.Id == id);
            _ed = new EditorState
            {
                Id = scene.Id, IsNew = false, Name = scene.Name, Color = scene.ColorHex, Icon = scene.IconGlyph,
                Hotkey = scene.Hotkey, AudioPattern = scene.AudioNamePattern, DisableWatchdog = scene.DisableWatchdog,
                Displays = _displayStatuses.Select(s =>
                {
                    var existing = scene.Displays.FirstOrDefault(d => d.DisplayRegistryEntryId == s.Entry.Id);
                    return existing?.Clone() ?? new DisplayPlacement { DisplayRegistryEntryId = s.Entry.Id, PositionX = s.CurrentPositionX, PositionY = s.CurrentPositionY };
                }).ToList(),
            };
        }

        EdTitle.Text = isNew ? "Nouvelle scène" : "Modifier la scène";
        EdName.Text = _ed.Name;
        EdDelete.Visibility = isNew ? Visibility.Collapsed : Visibility.Visible;
        EdHotkey.Text = string.IsNullOrEmpty(_ed.Hotkey) ? "Aucun" : _ed.Hotkey;
        EdWatchdogDisable.IsChecked = _ed.DisableWatchdog;

        FillEdAudio();       // tout de suite, avec la dernière liste connue
        RefreshAudioNames(); // puis mise à jour en arrière-plan

        BuildEdSwatches();
        BuildEdMonitors();
        SyncEdPreview();

        EditorOverlay.Visibility = Visibility.Visible;
        if (isNew) { EdName.Focus(); EdName.SelectAll(); }
    }

    /// <summary>Remplit la liste des sorties audio de l'éditeur avec la dernière liste connue.
    /// La sortie choisie dans la scène reste affichée même si elle n'est pas (ou pas encore) dans
    /// la liste, pour ne jamais montrer « Ne pas changer » à la place d'un choix existant.</summary>
    private void FillEdAudio()
    {
        if (_ed is null) return;

        _edSync = true;
        EdAudio.Items.Clear();
        EdAudio.Items.Add("Ne pas changer");
        foreach (var name in _audioNames) EdAudio.Items.Add(name);

        var selected = 0;
        if (!string.IsNullOrEmpty(_ed.AudioPattern))
        {
            selected = _audioNames.ToList().FindIndex(name => Like(name, _ed.AudioPattern)) + 1;
            if (selected == 0)
            {
                EdAudio.Items.Add(_ed.AudioPattern);
                selected = EdAudio.Items.Count - 1;
            }
        }

        EdAudio.SelectedIndex = selected;
        _edSync = false;
    }

    /// <summary>Relit la liste des sorties audio en arrière-plan, puis met l'éditeur à jour s'il
    /// est ouvert.</summary>
    private async void RefreshAudioNames()
    {
        if (_audioNamesLoading) return;
        _audioNamesLoading = true;
        try
        {
            _audioNames = await Task.Run(AudioEngine.ListPlaybackDeviceNames);
        }
        catch (Exception ex)
        {
            ShowToast("Impossible de lister les sorties audio : " + ex.Message);
        }
        finally
        {
            _audioNamesLoading = false;
        }

        FillEdAudio();
    }

    /// <summary>Lit en arrière-plan la sortie audio actuelle de Windows et la retient pour la
    /// scène en cours d'édition, si c'est toujours la même quand la réponse arrive.</summary>
    private async void CaptureCurrentAudio()
    {
        var editing = _ed;
        string? current;
        try
        {
            current = await Task.Run(AudioEngine.GetCurrentDefaultPlaybackName);
        }
        catch (Exception ex)
        {
            ShowToast("Impossible de lire la sortie audio actuelle : " + ex.Message);
            return;
        }

        if (current is null || editing is null || !ReferenceEquals(_ed, editing)) return;
        editing.AudioPattern = current;
        FillEdAudio();
    }

    private void CloseEditor()
    {
        EditorOverlay.Visibility = Visibility.Collapsed;
        _ed = null;
    }

    private void BuildEdSwatches()
    {
        EdColors.Children.Clear();
        EdIcons.Children.Clear();
        if (_ed is null) return;

        foreach (var c in Palette)
        {
            var selected = c == _ed.Color;
            var b = new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)!), Cursor = Cursors.Hand,
                BorderThickness = new Thickness(2.5), BorderBrush = selected ? (Brush)FindResource("Text") : Brushes.Transparent,
            };
            b.MouseLeftButtonUp += (_, _) => { _ed!.Color = c; BuildEdSwatches(); SyncEdPreview(); };
            EdColors.Children.Add(b);
        }

        foreach (var glyph in IconSet)
        {
            var selected = glyph == _ed.Icon;
            var b = new Border
            {
                Width = 38, Height = 34, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 8, 0),
                Background = (Brush)FindResource(selected ? "AccentSoft" : "Field"),
                BorderThickness = new Thickness(1.5), BorderBrush = (Brush)FindResource(selected ? "Accent" : "Border"),
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 16, Foreground = (Brush)FindResource("Text"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            b.MouseLeftButtonUp += (_, _) => { _ed!.Icon = glyph; BuildEdSwatches(); };
            EdIcons.Children.Add(b);
        }
    }

    private void SyncEdPreview()
    {
        if (_ed is null) return;
        var draft = new Scene { ColorHex = _ed.Color, Displays = _ed.Displays };
        var w = EdPreview.ActualWidth > 20 ? EdPreview.ActualWidth : 620;
        var h = EdPreview.ActualHeight > 20 ? EdPreview.ActualHeight : 440;
        DrawPreview(EdPreview, draft, w, h, interactive: true);
        EdWarn.Visibility = SceneEngine.IsDisconnectedFromCurrent(draft, _snapshot!) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Appelée à chaque MouseMove pendant un glisser dans le canevas : doit rester bon
    /// marché, donc jamais de rescan ici (cf. _snapshot, un seul scan par ouverture d'éditeur).</summary>
    private void SyncEdPreviewWarning()
    {
        if (_ed is null) return;
        var draft = new Scene { ColorHex = _ed.Color, Displays = _ed.Displays };
        EdWarn.Visibility = SceneEngine.IsDisconnectedFromCurrent(draft, _snapshot!) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildEdMonitors()
    {
        EdMonitors.Children.Clear();
        if (_ed is null) return;

        foreach (var placement in _ed.Displays)
        {
            var status = StatusFor(placement.DisplayRegistryEntryId);
            var row = new Border { Style = (Style)FindResource("Card"), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(14, 12, 14, 12) };
            var outer = new StackPanel();

            // Ligne 1 : interrupteur, nom, principal — tient dans une colonne étroite.
            var topRow = new DockPanel();
            var onBox = new CheckBox { Style = (Style)FindResource("Switch") };
            onBox.IsChecked = placement.On;
            DockPanel.SetDock(onBox, Dock.Left);

            var primBtn = new RadioButton { Style = (Style)FindResource("Pill"), GroupName = "edprim", Content = "Principal", Margin = new Thickness(0), IsChecked = placement.On && placement.Primary, IsEnabled = placement.On };
            DockPanel.SetDock(primBtn, Dock.Right);

            var titles = new StackPanel { Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock { Text = status?.Entry.DisplayLabel ?? placement.DisplayRegistryEntryId, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            if (status?.IsConnectedNow != true)
                titles.Children.Add(new TextBlock { Text = "Non connecté actuellement", FontSize = 11, Foreground = (Brush)FindResource("Warn") });

            onBox.Checked += (_, _) => { placement.On = true; EnsureEdPrimary(); SettleEdLayout(); BuildEdMonitors(); SyncEdPreview(); };
            onBox.Unchecked += (_, _) => { placement.On = false; placement.Primary = false; EnsureEdPrimary(); SettleEdLayout(); BuildEdMonitors(); SyncEdPreview(); };
            primBtn.Checked += (_, _) => { if (_edSync) return; foreach (var d in _ed.Displays) d.Primary = false; placement.Primary = true; SettleEdLayout(); SyncEdPreview(); };

            topRow.Children.Add(onBox);
            topRow.Children.Add(primBtn);
            topRow.Children.Add(titles);
            outer.Children.Add(topRow);

            // Ligne 2 : résolution, puis fréquence. Les fréquences proposées dépendent de la
            // résolution retenue ; « automatique » dit toujours ce qu'il donnera.
            if (placement.On)
                outer.Children.Add(BuildEdModeRow(placement, status?.Modes ?? ModeCatalog.Unknown));

            row.Child = outer;
            EdMonitors.Children.Add(row);
        }
    }

    private Grid BuildEdModeRow(DisplayPlacement placement, ModeCatalog modes)
    {
        var sizeCombo = new ComboBox { Style = (Style)FindResource("Combo"), Height = 30 };
        var rateCombo = new ComboBox { Style = (Style)FindResource("Combo"), Height = 30 };
        Grid.SetColumn(rateCombo, 2);

        var line = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        line.Children.Add(sizeCombo);
        line.Children.Add(rateCombo);

        DisplaySize? ChosenSize() => placement.ResolutionWidth is { } w && placement.ResolutionHeight is { } h ? new DisplaySize(w, h) : null;

        // Une valeur déjà dans la scène reste proposée même si l'écran ne l'annonce pas (ou plus).
        var sizes = modes.Resolutions.ToList();
        if (ChosenSize() is { } storedSize && !sizes.Contains(storedSize)) sizes.Insert(0, storedSize);

        sizeCombo.Items.Add(modes.AutomaticResolution is { } automaticSize ? $"Automatique ({automaticSize})" : "Automatique");
        foreach (var size in sizes) sizeCombo.Items.Add(size.ToString());
        sizeCombo.SelectedIndex = ChosenSize() is { } chosen ? sizes.IndexOf(chosen) + 1 : 0;

        var rates = new List<int>();
        var filling = false;
        void FillRates()
        {
            filling = true;
            var size = ChosenSize() ?? modes.AutomaticResolution;
            rates = size is { } known ? modes.RefreshRatesAt(known).ToList() : new List<int>();
            if (placement.RefreshRateHz is { } storedRate && !rates.Contains(storedRate)) rates.Insert(0, storedRate);

            rateCombo.Items.Clear();
            rateCombo.Items.Add(size is { } s && modes.AutomaticRefreshRateAt(s) is { } automaticRate ? $"Automatique ({automaticRate} Hz)" : "Automatique");
            foreach (var rate in rates) rateCombo.Items.Add($"{rate} Hz");
            rateCombo.SelectedIndex = placement.RefreshRateHz is { } chosenRate ? rates.IndexOf(chosenRate) + 1 : 0;
            filling = false;
        }
        FillRates();

        sizeCombo.SelectionChanged += (_, _) =>
        {
            var picked = sizeCombo.SelectedIndex <= 0 ? (DisplaySize?)null : sizes[sizeCombo.SelectedIndex - 1];
            placement.ResolutionWidth = picked?.Width;
            placement.ResolutionHeight = picked?.Height;

            // Une fréquence choisie qui n'existe pas à la nouvelle résolution repasse en automatique.
            var size = picked ?? modes.AutomaticResolution;
            if (placement.RefreshRateHz is { } kept && (size is not { } known || !modes.RefreshRatesAt(known).Contains(kept)))
                placement.RefreshRateHz = null;

            FillRates();
            SettleEdLayout();
            SyncEdPreview();
        };
        rateCombo.SelectionChanged += (_, _) =>
        {
            if (filling) return;
            placement.RefreshRateHz = rateCombo.SelectedIndex <= 0 ? null : rates[rateCombo.SelectedIndex - 1];
        };

        return line;
    }

    /// <summary>Après un changement qui n'est pas un glisser (écran allumé ou éteint, écran
    /// principal ou résolution modifiés) : les écrans allumés se recollent autour du principal.</summary>
    private void SettleEdLayout()
    {
        if (_ed is not null) SceneLayout.Settle(_ed.Displays, StatusFor);
    }

    private void EnsureEdPrimary()
    {
        if (_ed is null) return;
        var on = _ed.Displays.Where(d => d.On).ToList();
        if (on.Count == 0) return;
        if (!on.Any(d => d.Primary)) on[0].Primary = true;
    }

    private void SaveEditor()
    {
        if (_ed is null) return;
        var name = EdName.Text.Trim();
        if (string.IsNullOrEmpty(name)) { ShowToast("Donne un nom à la scène"); return; }
        if (!_ed.Displays.Any(d => d.On)) { ShowToast("Au moins un écran doit rester allumé"); return; }

        _ed.DisableWatchdog = EdWatchdogDisable.IsChecked == true;

        if (_ed.IsNew)
        {
            var scene = new Scene { Name = name, ColorHex = _ed.Color, IconGlyph = _ed.Icon, Hotkey = _ed.Hotkey, AudioNamePattern = _ed.AudioPattern, Displays = _ed.Displays, DisableWatchdog = _ed.DisableWatchdog };
            _scenes.Add(scene);
        }
        else
        {
            var scene = _scenes.First(s => s.Id == _ed.Id);
            scene.Name = name; scene.ColorHex = _ed.Color; scene.IconGlyph = _ed.Icon;
            scene.Hotkey = _ed.Hotkey; scene.AudioNamePattern = _ed.AudioPattern; scene.Displays = _ed.Displays;
            scene.DisableWatchdog = _ed.DisableWatchdog;
        }

        SceneStore.Save(_scenes);
        CloseEditor();
        RefreshAll();
        ShowToast($"Scène « {name} » enregistrée");
    }

    // ============================================================== raccourci clavier (capture)

    private static string? GetCombo(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.None) return null;

        var mods = Keyboard.Modifiers;
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (parts.Count == 0) return null;

        var name = key.ToString();
        if (name.StartsWith("D") && name.Length == 2 && char.IsDigit(name[1])) name = name[1..];
        else if (name.StartsWith("NumPad") && name.Length == 7) name = "Num" + name[6];

        parts.Add(name);
        return string.Join("+", parts);
    }

    // ============================================================== petits utilitaires

    private static bool Like(string name, string pattern)
    {
        var regex = "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return System.Text.RegularExpressions.Regex.IsMatch(name, regex, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    private static string Short(string name)
    {
        var first = name.Split(' ')[0];
        return first.Length <= 4 ? first.ToUpperInvariant() : first[..4];
    }

    private static string ShortAudio(string pattern)
    {
        const int maxLength = 18;
        var name = pattern.Trim('*').Trim();
        return name.Length <= maxLength ? name : name[..(maxLength - 1)].TrimEnd() + "…";
    }

    private void ShowToast(string text)
    {
        ToastText.Text = text;
        Toast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    // ============================================================== câblage des événements XAML

    private void WireEvents()
    {
        NavScenes.Checked += (_, _) => ShowPage("scenes");
        NavScreens.Checked += (_, _) => ShowPage("screens");
        NavSettings.Checked += (_, _) => ShowPage("settings");
        BtnNew.Click += (_, _) => OpenEditor(null);

        ThemeDark.Checked += (_, _) => { _settings.Theme = "dark"; SettingsStore.Save(_settings); ApplyTheme("dark"); RefreshAll(); };
        ThemeSys.Checked += (_, _) => { _settings.Theme = "system"; SettingsStore.Save(_settings); ApplyTheme("system"); RefreshAll(); };
        ThemeLight.Checked += (_, _) => { _settings.Theme = "light"; SettingsStore.Save(_settings); ApplyTheme("light"); RefreshAll(); };

        SetAutostart.Checked += (_, _) => SaveAutostart(true);
        SetAutostart.Unchecked += (_, _) => SaveAutostart(false);
        SetTray.Checked += (_, _) => { _settings.MinimizeToTray = true; SettingsStore.Save(_settings); };
        SetTray.Unchecked += (_, _) => { _settings.MinimizeToTray = false; SettingsStore.Save(_settings); };
        SetConfirm.Checked += (_, _) => { _settings.ConfirmRiskyScenes = true; SettingsStore.Save(_settings); };
        SetConfirm.Unchecked += (_, _) => { _settings.ConfirmRiskyScenes = false; SettingsStore.Save(_settings); };
        SetHotkeys.Checked += (_, _) => { _settings.HotkeysEnabled = true; SettingsStore.Save(_settings); };
        SetHotkeys.Unchecked += (_, _) => { _settings.HotkeysEnabled = false; SettingsStore.Save(_settings); };

        Delay10.Checked += (_, _) => { _settings.ConfirmDelaySeconds = 10; SettingsStore.Save(_settings); };
        Delay15.Checked += (_, _) => { _settings.ConfirmDelaySeconds = 15; SettingsStore.Save(_settings); };
        Delay30.Checked += (_, _) => { _settings.ConfirmDelaySeconds = 30; SettingsStore.Save(_settings); };

        EdClose.Click += (_, _) => CloseEditor();
        EdCancel.Click += (_, _) => CloseEditor();
        EdScrim.MouseLeftButtonUp += (_, _) => CloseEditor();
        EdSave.Click += (_, _) => SaveEditor();
        EdDelete.Click += (_, _) => { var id = _ed?.Id; CloseEditor(); if (id is not null) DeleteSceneById(id); };
        EdCapture.Click += (_, _) => CaptureCurrentState();
        // Le canevas n'a pas de taille fixe (modale redimensionnable) : on redessine à sa vraie
        // taille dès qu'elle change, au lieu de deviner une valeur à l'ouverture.
        EdPreview.SizeChanged += (_, _) => SyncEdPreview();

        EdAudio.SelectionChanged += (_, _) =>
        {
            if (_edSync || _ed is null) return;
            _ed.AudioPattern = EdAudio.SelectedIndex <= 0 ? "" : (string)EdAudio.SelectedItem;
        };

        EdHotkey.PreviewKeyDown += (_, e) =>
        {
            e.Handled = true;
            if (_ed is null) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.Back or Key.Delete) { _ed.Hotkey = ""; EdHotkey.Text = "Aucun"; return; }
            var combo = GetCombo(e);
            if (combo is null) return;
            var other = _scenes.FirstOrDefault(s => s.Hotkey == combo && s.Id != _ed.Id);
            if (other is not null) { ShowToast($"{combo} est déjà utilisé par « {other.Name} »"); return; }
            _ed.Hotkey = combo;
            EdHotkey.Text = combo;
        };
        EdHotkeyClear.Click += (_, _) => { if (_ed is not null) { _ed.Hotkey = ""; EdHotkey.Text = "Aucun"; } };

        ConfirmKeep.Click += (_, _) => { HideConfirm(); ShowToast("Configuration conservée"); };
        ConfirmRevert.Click += (_, _) => UndoScene();

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && EditorOverlay.Visibility == Visibility.Visible) { CloseEditor(); e.Handled = true; return; }
            if (EditorOverlay.Visibility == Visibility.Visible) return;
            var combo = GetCombo(e);
            if (combo is null) return;
            var scene = _scenes.FirstOrDefault(s => s.Hotkey == combo);
            if (scene is not null) { ApplySceneById(scene.Id); e.Handled = true; }
        };

        Closing += (_, e) =>
        {
            if (!_settings.MinimizeToTray) return;
            // Le process se ferme réellement (pas de Hide()) : c'est le tray qui reste résident
            // en permanence et relance cette fenêtre à la demande. Cf. décision RAM du plan.
        };
    }

    /// <summary>Le tray (process résident, seul concerné par le démarrage automatique) applique
    /// réellement ce réglage : il surveille settings.json et se (dés)enregistre lui-même avec son
    /// propre chemin d'exe, dès qu'il tourne. Ici on ne fait qu'enregistrer le choix.</summary>
    private void SaveAutostart(bool enabled)
    {
        _settings.StartWithWindows = enabled;
        SettingsStore.Save(_settings);
    }

    private void CaptureCurrentState()
    {
        if (_ed is null) return;
        _snapshot = SceneEngine.Snapshot();
        _displayStatuses = _snapshot.Statuses.ToList();
        _ed.Displays = _displayStatuses.Select(s =>
        {
            var previous = _ed.Displays.FirstOrDefault(d => d.DisplayRegistryEntryId == s.Entry.Id);
            // Le mode réel n'est noté que s'il n'est pas celui qu'« automatique » donnerait.
            var explicitMode = s.CurrentMode is { } current && current != s.Modes.Resolve(null, null, null) ? current : null;
            return new DisplayPlacement
            {
                DisplayRegistryEntryId = s.Entry.Id,
                On = s.IsActiveNow,
                Primary = s.IsPrimaryNow,
                PositionX = s.IsActiveNow ? s.CurrentPositionX : previous?.PositionX ?? 0,
                PositionY = s.IsActiveNow ? s.CurrentPositionY : previous?.PositionY ?? 0,
                ResolutionWidth = explicitMode?.Width,
                ResolutionHeight = explicitMode?.Height,
                RefreshRateHz = explicitMode?.RefreshRateHz,
            };
        }).ToList();
        CaptureCurrentAudio();
        BuildEdMonitors();
        SyncEdPreview();
        ShowToast("État actuel des écrans capturé");
    }
}
