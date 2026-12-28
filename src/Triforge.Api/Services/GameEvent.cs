using System;
using System.Collections.Generic;

using Triforge.Diagnostics;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// When a handler of an event is called, beside the other mods' (<see cref="GameEvent{T}.Subscribe(Action{T}, HandlerOrder)"/>):
/// the first ones first, and in the order they subscribed within one of these. One called later sees what those before it changed.
/// </summary>
public enum HandlerOrder
{
    /// <summary>Before all the others: what they are given is as the game made it.</summary>
    First,
    /// <summary>Before most.</summary>
    Early,
    /// <summary>As a handler that says nothing.</summary>
    Normal,
    /// <summary>After most.</summary>
    Late,
    /// <summary>After all the others: it has the last word.</summary>
    Last,
}

/// <summary>
/// One kind of event. Mods subscribe with <see cref="Subscribe(Action{T})"/>; the game raises it. A handler that throws is
/// logged and skipped: one broken mod never stops the game or the other mods' handlers.
/// </summary>
public sealed class GameEvent<T>
{
    private readonly List<Action<T>> _handlers = new();   // in the order they are called
    private Action<T>[] _snapshot = Array.Empty<Action<T>>();
    private HandlerOrders _orders;

    /// <summary>Name shown in the log when a handler fails ("Player.Damaged").</summary>
    public string Name { get; }

    internal GameEvent(string name) { Name = name; }

    /// <summary>True when at least one handler is subscribed (the game skips the work of an unused event).</summary>
    internal bool HasHandlers => _snapshot.Length != 0;

    /// <summary>Calls <paramref name="handler"/> each time the event happens. Returns a token that unsubscribes.</summary>
    public IDisposable Subscribe(Action<T> handler) => Subscribe(handler, HandlerOrder.Normal);

    /// <summary>The same, before or after the other mods' handlers.</summary>
    public IDisposable Subscribe(Action<T> handler, HandlerOrder order)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _orders.Insert(_handlers, handler, order);
        _snapshot = _handlers.ToArray();
        return new Subscription(this, handler);
    }

    /// <summary>Stops calling <paramref name="handler"/> (as disposing its token does).</summary>
    public void Unsubscribe(Action<T> handler)
    {
        if (!_handlers.Remove(handler))
            return;
        _orders.Removed(handler);
        _snapshot = _handlers.ToArray();
    }

    internal void Raise(T args)
    {
        bool timed = ModTimes.On;   // (a benchmark measures the mods)
        foreach (var h in _snapshot)
        {
            if (timed) ModTimes.Enter(h);
            try { h(args); }
            catch (Exception ex) { ModLog.HandlerFailed(Name, h, ex); }
            if (timed) ModTimes.Leave();
        }
    }

    private sealed class Subscription : IDisposable
    {
        private GameEvent<T> _event;
        private readonly Action<T> _handler;
        public Subscription(GameEvent<T> e, Action<T> h) { _event = e; _handler = h; }
        public void Dispose() { _event?.Unsubscribe(_handler); _event = null; }
    }
}

// The handlers of an event that are not of the normal order (none, for most events).
internal struct HandlerOrders
{
    private Dictionary<Delegate, HandlerOrder> _of;

    private readonly HandlerOrder Of(Delegate handler) => _of != null && _of.TryGetValue(handler, out var p) ? p : HandlerOrder.Normal;

    /// <summary>Puts a handler after those of its order, before the later ones.</summary>
    public void Insert<T>(List<T> handlers, T handler, HandlerOrder order) where T : Delegate
    {
        if (order != Of(handler))
            (_of ??= new())[handler] = order;
        int at = handlers.Count;
        while (at > 0 && Of(handlers[at - 1]) > order)
            at--;
        handlers.Insert(at, handler);
    }

    public readonly void Removed(Delegate handler) => _of?.Remove(handler);
}

/// <summary>
/// One kind of event that tells only that it happened (a person talked to, the controls changed). Mods subscribe with
/// <see cref="Subscribe(Action)"/>; a handler that throws is logged and skipped, as for <see cref="GameEvent{T}"/>.
/// </summary>
public sealed class GameEvent
{
    private readonly List<Action> _handlers = new();   // in the order they are called
    private Action[] _snapshot = Array.Empty<Action>();
    private HandlerOrders _orders;

    /// <summary>Name shown in the log when a handler fails.</summary>
    public string Name { get; }

    internal GameEvent(string name) { Name = name; }

    internal bool HasHandlers => _snapshot.Length != 0;

    /// <summary>Calls <paramref name="handler"/> each time the event happens. Returns a token that unsubscribes.</summary>
    public IDisposable Subscribe(Action handler) => Subscribe(handler, HandlerOrder.Normal);

    /// <summary>The same, before or after the other mods' handlers.</summary>
    public IDisposable Subscribe(Action handler, HandlerOrder order)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _orders.Insert(_handlers, handler, order);
        _snapshot = _handlers.ToArray();
        return new Subscription(this, handler);
    }

    /// <summary>Stops calling <paramref name="handler"/> (as disposing its token does).</summary>
    public void Unsubscribe(Action handler)
    {
        if (!_handlers.Remove(handler))
            return;
        _orders.Removed(handler);
        _snapshot = _handlers.ToArray();
    }

    internal void Raise()
    {
        bool timed = ModTimes.On;   // (a benchmark measures the mods)
        foreach (var h in _snapshot)
        {
            if (timed) ModTimes.Enter(h);
            try { h(); }
            catch (Exception ex) { ModLog.HandlerFailed(Name, h, ex); }
            if (timed) ModTimes.Leave();
        }
    }

    private sealed class Subscription : IDisposable
    {
        private GameEvent _event;
        private readonly Action _handler;
        public Subscription(GameEvent e, Action h) { _event = e; _handler = h; }
        public void Dispose() { _event?.Unsubscribe(_handler); _event = null; }
    }
}
