using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DisplayScenes.App;

/// <summary>
/// La grille des cartes : des colonnes de même largeur qui remplissent toute la place, des
/// rangées de même hauteur (géométrie dans <see cref="CardGridLayout"/>). Une carte se range par
/// glisser-déposer : elle suit la main, les autres lui font de la place au fur et à mesure, et au
/// lâcher la grille signale le déplacement par <see cref="Reordered"/>.
/// Les cartes marquées <c>CanReorder = false</c> ne bougent pas et restent à la fin.
/// </summary>
public sealed class CardGrid : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth), typeof(double), typeof(CardGrid),
        new FrameworkPropertyMetadata(340d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(CardGrid),
        new FrameworkPropertyMetadata(16d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty CanReorderProperty = DependencyProperty.RegisterAttached(
        "CanReorder", typeof(bool), typeof(CardGrid), new PropertyMetadata(true));

    /// <summary>La largeur en dessous de laquelle une carte ne descend pas.</summary>
    public double MinItemWidth
    {
        get => (double)GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    /// <summary>L'espace entre deux cartes voisines.</summary>
    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    public static bool GetCanReorder(UIElement card) => (bool)card.GetValue(CanReorderProperty);
    public static void SetCanReorder(UIElement card, bool value) => card.SetValue(CanReorderProperty, value);

    /// <summary>Une carte a été lâchée ailleurs : (place d'origine, nouvelle place). L'ordre des
    /// cartes dans la grille est déjà à jour.</summary>
    public event Action<int, int>? Reordered;

    private static readonly Duration GlideDuration = TimeSpan.FromMilliseconds(180);

    private CardGridLayout.Fit _fit = new(1, 0);
    private double _rowHeight;
    private readonly Dictionary<UIElement, Point> _origins = new();

    // Le geste en cours : la carte pressée, puis (une fois la main assez loin) la carte tenue.
    private UIElement? _pressed;
    private Point _pressedAt;
    private UIElement? _held;
    private int _from;
    private int _to;
    private Point _heldOrigin;
    private Vector _handTravel;
    private bool _settling;

    // ------------------------------------------------------------------ mise en place

    protected override Size MeasureOverride(Size availableSize)
    {
        _fit = CardGridLayout.FitColumns(availableSize.Width, MinItemWidth, Gap);

        _rowHeight = 0;
        foreach (UIElement card in InternalChildren)
        {
            card.Measure(new Size(_fit.ItemWidth, double.PositiveInfinity));
            _rowHeight = Math.Max(_rowHeight, card.DesiredSize.Height);
        }

        var rows = (InternalChildren.Count + _fit.Columns - 1) / _fit.Columns;
        return new Size(
            _fit.Columns * _fit.ItemWidth + (_fit.Columns - 1) * Gap,
            rows * _rowHeight + Math.Max(0, rows - 1) * Gap);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var order = InternalChildren.Cast<UIElement>().ToList();
        if (_held is not null)
        {
            order.Remove(_held);
            order.Insert(_to, _held);
        }

        var previous = new Dictionary<UIElement, Point>(_origins);
        _origins.Clear();

        for (var index = 0; index < order.Count; index++)
        {
            var card = order[index];
            var (x, y) = CardGridLayout.SlotOrigin(index, _fit, _rowHeight, Gap);
            var origin = new Point(x, y);
            card.Arrange(new Rect(origin, new Size(_fit.ItemWidth, _rowHeight)));
            _origins[card] = origin;

            if (card == _held)
            {
                // La carte tenue reste sous la main, quelle que soit la case qu'on lui réserve.
                var shift = ShiftOf(card);
                shift.X = _heldOrigin.X + _handTravel.X - origin.X;
                shift.Y = _heldOrigin.Y + _handTravel.Y - origin.Y;
            }
            else if ((_held is not null || _settling) && previous.TryGetValue(card, out var before) && before != origin)
            {
                Glide(card, before - origin);
            }
        }

        return finalSize;
    }

    protected override void OnVisualChildrenChanged(DependencyObject visualAdded, DependencyObject visualRemoved)
    {
        base.OnVisualChildrenChanged(visualAdded, visualRemoved);
        // Les cartes ont été reconstruites en plein geste : le geste n'a plus d'objet.
        if (visualRemoved is not null && (visualRemoved == _held || visualRemoved == _pressed)) Forget();
    }

    // ------------------------------------------------------------------ glisser-déposer

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        if (_held is not null) return;

        var card = CardUnder(e.OriginalSource as DependencyObject, out var onButton);
        _pressed = card is not null && !onButton && GetCanReorder(card) ? card : null;
        _pressedAt = e.GetPosition(this);
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (e.LeftButton != MouseButtonState.Pressed) { _pressed = null; return; }

        var hand = e.GetPosition(this);
        if (_held is null)
        {
            if (_pressed is null) return;
            var travel = hand - _pressedAt;
            if (Math.Abs(travel.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(travel.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            PickUp(_pressed);
        }

        _handTravel = hand - _pressedAt;

        // La case visée est celle où se trouve le milieu de la carte tenue.
        var reorderable = InternalChildren.Cast<UIElement>().Count(GetCanReorder);
        _to = CardGridLayout.SlotAt(
            _heldOrigin.X + _handTravel.X + _fit.ItemWidth / 2,
            _heldOrigin.Y + _handTravel.Y + _rowHeight / 2,
            _fit, _rowHeight, Gap, reorderable);

        InvalidateArrange();
        e.Handled = true;
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        _pressed = null;
        if (_held is null) return;

        PutDown(_to);
        e.Handled = true;
    }

    /// <summary>La main a été retirée de force (changement de fenêtre...) : la carte retourne à
    /// sa place d'origine.</summary>
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_held is not null) PutDown(_from);
    }

    private void PickUp(UIElement card)
    {
        _held = card;
        _from = _to = InternalChildren.IndexOf(card);
        _heldOrigin = _origins.TryGetValue(card, out var origin) ? origin : default;

        // On repart de la position affichée, même si la carte était encore en train de glisser.
        var shift = ShiftOf(card);
        var (x, y) = (shift.X, shift.Y);
        shift.BeginAnimation(TranslateTransform.XProperty, null);
        shift.BeginAnimation(TranslateTransform.YProperty, null);
        _heldOrigin += new Vector(x, y);

        SetZIndex(card, 100);
        card.Opacity = 0.94;
        CaptureMouse();
    }

    private void PutDown(int at)
    {
        var card = _held!;
        var from = _from;
        Forget();
        ReleaseMouseCapture();

        if (at != from)
        {
            InternalChildren.RemoveAt(from);
            InternalChildren.Insert(at, card);
        }

        // Tout le monde rejoint sa case en glissant, la carte lâchée comprise.
        _settling = true;
        InvalidateArrange();
        UpdateLayout();
        _settling = false;

        card.Opacity = 1;
        Glide(card, default, whenDone: () => SetZIndex(card, 0));
        if (at != from) Reordered?.Invoke(from, at);
    }

    private void Forget()
    {
        _held = null;
        _pressed = null;
    }

    /// <summary>La carte de la grille qui contient l'élément, et si cet élément est dans un
    /// bouton : un bouton se clique, il ne sert pas à attraper la carte.</summary>
    private UIElement? CardUnder(DependencyObject? element, out bool onButton)
    {
        onButton = false;
        while (element is not null && element != this)
        {
            if (element is ButtonBase) onButton = true;
            var parent = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
            if (parent == this) return element as UIElement;
            element = parent;
        }
        return null;
    }

    // ------------------------------------------------------------------ mouvement

    private static TranslateTransform ShiftOf(UIElement card)
    {
        if (card.RenderTransform is TranslateTransform existing && !existing.IsFrozen) return existing;
        var shift = new TranslateTransform();
        card.RenderTransform = shift;
        return shift;
    }

    /// <summary>Fait glisser la carte jusqu'à sa case, en partant de <paramref name="from"/>
    /// (décalage par rapport à cette case) ajouté à ce qui lui restait à parcourir.</summary>
    private static void Glide(UIElement card, Vector from, Action? whenDone = null)
    {
        var shift = ShiftOf(card);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var alongX = new DoubleAnimation(shift.X + from.X, 0, GlideDuration) { EasingFunction = ease };
        var alongY = new DoubleAnimation(shift.Y + from.Y, 0, GlideDuration) { EasingFunction = ease };
        if (whenDone is not null) alongX.Completed += (_, _) => whenDone();

        // Les valeurs de repos sont remises à zéro : une fois le mouvement fini, la carte est à sa case.
        shift.BeginAnimation(TranslateTransform.XProperty, null);
        shift.BeginAnimation(TranslateTransform.YProperty, null);
        shift.X = 0;
        shift.Y = 0;
        shift.BeginAnimation(TranslateTransform.XProperty, alongX);
        shift.BeginAnimation(TranslateTransform.YProperty, alongY);
    }
}

/// <summary>Donne à son contenu une hauteur proportionnelle à sa largeur : la zone garde la même
/// forme quelle que soit la largeur de la carte.</summary>
public sealed class AspectRatioBox : Decorator
{
    /// <summary>Hauteur divisée par largeur.</summary>
    public double Ratio { get; set; } = 0.5;

    protected override Size MeasureOverride(Size constraint)
    {
        var width = double.IsInfinity(constraint.Width) ? 0 : constraint.Width;
        var size = new Size(width, Math.Round(width * Ratio));
        Child?.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        Child?.Arrange(new Rect(arrangeSize));
        return arrangeSize;
    }
}
