using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI.ViewManagement;
namespace CourseOrganizer.App.Services;

/// <summary>One replaceable animation per element. File operations never await motion.</summary>
public sealed class MotionService : IDisposable
{
    public const int Quick = 110, NavigateDuration = 155, ExpandDuration = 165, SemesterDuration = 180;
    readonly DispatcherQueue dispatcher;
    readonly UISettings system = new();
    readonly Dictionary<FrameworkElement, Running> running = new();
    readonly List<ConnectedAnimation> connections = new();
    Action? cancelLayout;
    bool disposed;
    long connectedGeneration;
    record Running(Storyboard Story, Action Settle, EventHandler<object> Completed);
    bool watching;
    public bool Enabled
    {
        get
        {
            if (disposed) return false;
            try { return system.AnimationsEnabled; }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }
    }

    public MotionService(DispatcherQueue dispatcher)
    {
        this.dispatcher = dispatcher;
        try
        {
            system.AnimationsEnabledChanged += AnimationsChanged;
            watching = true;
        }
        catch (System.Runtime.InteropServices.COMException) { /* Read the setting on each transition. */ }
    }
    void AnimationsChanged(UISettings sender, UISettingsAnimationsEnabledChangedEventArgs args) =>
        dispatcher.TryEnqueue(() =>
                              {
                                  if (!Enabled)
                                      SettleAll();
                              });

    public void Stop(FrameworkElement element, bool settle = false)
    {
        if (!running.Remove(element, out var state))
            return;
        state.Story.Completed -= state.Completed;
        state.Story.Stop();
        if (settle)
            state.Settle();
    }
    void Start(FrameworkElement element, Storyboard story, Action settle)
    {
        Stop(element);
        if (!Enabled)
        {
            settle();
            return;
        }
        Running? state = null;
        EventHandler<object> completed = (_, _) =>
        {
            if (!running.TryGetValue(element, out var active) || !ReferenceEquals(active, state))
                return;
            running.Remove(element);
            story.Completed -= active.Completed;
            story.Stop();
            settle();
        };
        state = new Running(story, settle, completed);
        running[element] = state;
        story.Completed += completed;
        try
        {
            story.Begin();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or
                                      System.Runtime.InteropServices.COMException)
        {
            running.Remove(element);
            story.Completed -= completed;
            story.Stop();
            settle();
        }
    }
    static DoubleAnimation Track(DependencyObject target, string property, double from, double to,
                                 int milliseconds, bool layout = false)
    {
        var animation =
            new DoubleAnimation { From = from, To = to, Duration = TimeSpan.FromMilliseconds(milliseconds),
                                  EnableDependentAnimation = layout,
                                  EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        return animation;
    }
    public void Entrance(FrameworkElement element, double distance = 4, int duration = NavigateDuration)
    {
        Stop(element);
        var transform = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        element.RenderTransform = transform;
        element.Opacity = 1;
        transform.Y = 0;
        var story = new Storyboard();
        story.Children.Add(Track(element, "Opacity", .72, 1, duration));
        story.Children.Add(Track(transform, "Y", distance, 0, duration));
        Start(element, story,
              () =>
              {
                  element.Opacity = 1;
                  transform.Y = 0;
              });
    }
    public void Rotate(FrameworkElement element, RotateTransform turn, double angle, bool animate)
    {
        var from = turn.Angle;
        Stop(element);
        turn.Angle = angle;
        if (!animate || !Enabled || from == angle) return;
        var story = new Storyboard();
        story.Children.Add(Track(turn, "Angle", from, angle, ExpandDuration));
        Start(element, story, () => turn.Angle = angle);
    }

    public void Fade(FrameworkElement element, double target, bool animate = true)
    {
        var from = element.Opacity;
        Stop(element);
        element.Opacity = target;
        if (!animate)
            return;
        var story = new Storyboard();
        story.Children.Add(Track(element, "Opacity", from, target, Quick));
        Start(element, story, () => element.Opacity = target);
    }
    public void Length(FrameworkElement element, bool width, double target, Action settled)
    {
        var from = width ? element.ActualWidth : element.ActualHeight;
        Stop(element);
        // The final base value is established before animation; stopping restores a valid final layout.
        if (width)
            element.Width = target;
        else
            element.Height = target;
        var story = new Storyboard();
        story.Children.Add(Track(element, width ? "Width" : "Height", from, target, ExpandDuration, true));
        Start(element, story, settled);
    }
    public void CancelConnected()
    {
        ++connectedGeneration;
        cancelLayout?.Invoke();
        cancelLayout = null;
        foreach (var animation in connections)
        {
            try { animation.Cancel(); }
            catch (System.Runtime.InteropServices.COMException) { }
        }
        connections.Clear();
    }
    public bool PrepareConnected(string key, UIElement? source)
    {
        if (!Enabled || source is not FrameworkElement { ActualWidth : > 0, ActualHeight : > 0 })
            return false;
        try
        {
            var animation = ConnectedAnimationService.GetForCurrentView().PrepareToAnimate(key, source);
            // Direct configuration is fast and symmetric, without the default gravity/scale flourish.
            animation.Configuration = new DirectConnectedAnimationConfiguration();
            connections.Add(animation);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }
    public void StartConnectedAfterLayout(FrameworkElement host, Func<(UIElement? Icon, UIElement? Title)> targets,
                                         Func<bool> stillCurrent)
    {
        if (!Enabled || connections.Count == 0)
        {
            CancelConnected();
            return;
        }
        var generation = connectedGeneration;
        Action? detach = null;
        var timeout = dispatcher.CreateTimer();
        timeout.Interval = TimeSpan.FromMilliseconds(350);
        timeout.IsRepeating = false;
        EventHandler<object>? layoutHandler = null;
        Windows.Foundation.TypedEventHandler<DispatcherQueueTimer, object>? tickHandler = null;
        void Detach()
        {
            if (layoutHandler != null)
                host.LayoutUpdated -= layoutHandler;
            timeout.Stop();
            if (tickHandler != null)
                timeout.Tick -= tickHandler;
            if (ReferenceEquals(cancelLayout, detach))
                cancelLayout = null;
        }
        bool TryStart()
        {
            if (generation != connectedGeneration)
            {
                Detach();
                return true;
            }
            if (!stillCurrent() || !Enabled)
            {
                CancelConnected();
                return true;
            }
            var (icon, title) = targets();
            if (icon is not FrameworkElement { ActualWidth : > 0, ActualHeight : > 0, IsLoaded : true })
                return false;
            Detach();
            try
            {
                var service = ConnectedAnimationService.GetForCurrentView();
                var iconAnimation = service.GetAnimation("CourseIcon");
                var titleAnimation = service.GetAnimation("CourseTitle");
                if (iconAnimation != null && !iconAnimation.TryStart(icon))
                    iconAnimation.Cancel();
                if (titleAnimation != null && (title == null || !titleAnimation.TryStart(title)))
                    titleAnimation.Cancel();
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException)
            {
                CancelConnected();
            }
            // Page entrance already supplies the fallback when either endpoint is unavailable.
            return true;
        }
        layoutHandler = (_, _) => TryStart();
        host.LayoutUpdated += layoutHandler;
        detach = Detach;
        cancelLayout = detach;
        tickHandler = (_, _) =>
        {
            if (!TryStart())
                CancelConnected();
        };
        timeout.Tick += tickHandler;
        timeout.Start();
        dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () =>
                                                           {
                                                               if (ReferenceEquals(cancelLayout, detach))
                                                                   TryStart();
                                                           });
    }
    void SettleAll()
    {
        CancelConnected();
        foreach (var element in running.Keys.ToArray())
            Stop(element, true);
    }
    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        if (watching)
        {
            try { system.AnimationsEnabledChanged -= AnimationsChanged; }
            catch (System.Runtime.InteropServices.COMException) { }
        }
        SettleAll();
    }
}
