using Moq;
using SmartParking.Booking.Domain.Entities;

namespace SmartParking.Booking.Tests.BugRepro;

// Shared helpers for the BugRepro suite. Not a test class: no traits, no [Fact].

/// <summary>One call that looks like "ask Payment to refund".</summary>
internal sealed record RefundCall(string Target, string Method, object?[] Arguments)
{
    /// <summary>First numeric value found in the arguments or in properties named *Amount* of the arguments.</summary>
    public decimal? Amount()
    {
        foreach (var arg in Arguments)
        {
            if (arg is null) continue;
            if (IsNumber(arg)) return Convert.ToDecimal(arg);
            foreach (var p in arg.GetType().GetProperties().Where(p => p.Name.Contains("Amount", StringComparison.OrdinalIgnoreCase)))
            {
                var v = p.GetValue(arg);
                if (v is not null && IsNumber(v)) return Convert.ToDecimal(v);
            }
        }
        return null;
    }

    private static bool IsNumber(object o) => o is int or long or decimal or double;

    public override string ToString() => $"{Target}.{Method}({string.Join(", ", Arguments.Select(a => a?.GetType().Name ?? "null"))})";
}

/// <summary>
/// Builds a handler/consumer through its public constructor with auto-created Moq mocks, so the tests do not
/// depend on which new dependency the fix adds, and detects refund requests on any of those dependencies.
/// Booking has no refund abstraction today; whatever the fix adds (a client method, a MassTransit publish,
/// a MediatR command) is detected by the word "Refund" in the method name or in the message type name.
/// </summary>
internal sealed class RefundProbe
{
    private readonly Dictionary<Type, Mock> _mocks = new();

    public Mock<T> Mock<T>() where T : class
    {
        if (!_mocks.TryGetValue(typeof(T), out var m))
        {
            m = new Mock<T>();
            _mocks[typeof(T)] = m;
        }
        return (Mock<T>)m;
    }

    public void Register<T>(Mock<T> mock) where T : class => _mocks[typeof(T)] = mock;

    public T Build<T>(params object[] overrides) where T : class => (T)Build(typeof(T), overrides);

    public object Build(Type type, params object[] overrides)
    {
        var ctor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        var args = ctor.GetParameters().Select(p => Resolve(p.ParameterType, overrides)).ToArray();
        return ctor.Invoke(args);
    }

    private object Resolve(Type pt, object[] overrides)
    {
        var o = overrides.FirstOrDefault(x => pt.IsInstanceOfType(x));
        if (o is not null) return o;
        if (!_mocks.TryGetValue(pt, out var mock))
        {
            if (pt.IsSealed)
            {
                throw new InvalidOperationException($"Cannot auto-mock sealed dependency {pt.Name}; pass it as an override.");
            }
            mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(pt))!;
            _mocks[pt] = mock;
        }
        return mock.Object;
    }

    public IReadOnlyList<RefundCall> RefundCalls()
    {
        var calls = new List<RefundCall>();
        foreach (var (type, mock) in _mocks)
        {
            foreach (var inv in mock.Invocations)
            {
                var nameHit = inv.Method.Name.Contains("Refund", StringComparison.OrdinalIgnoreCase);
                var argHit = inv.Arguments.Any(a => a is not null && a.GetType().Name.Contains("Refund", StringComparison.OrdinalIgnoreCase));
                if (nameHit || argHit)
                {
                    calls.Add(new RefundCall(type.Name, inv.Method.Name, inv.Arguments.ToArray()));
                }
            }
        }
        return calls;
    }

    public string Describe() => string.Join("; ", _mocks.Select(kv => $"{kv.Key.Name}[{kv.Value.Invocations.Count} calls]"));
}

internal static class ReservationFactory
{
    public static Reservation Pending(Guid userId, DateTime start, DateTime end, long total = 50_000, Guid? lotId = null, Guid? slotId = null) =>
        Reservation.CreatePending(
            lotId ?? Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotId ?? Guid.NewGuid(), "A-01",
            userId, "51A-12345", "car4", start, end, total);

    public static Reservation Confirmed(Guid userId, DateTime start, DateTime end, long total = 50_000, Guid? lotId = null)
    {
        var r = Pending(userId, start, end, total, lotId);
        r.MarkAsConfirmed();
        return r;
    }

    public static Reservation Expired(Guid userId, DateTime start, DateTime end, long total = 50_000)
    {
        var r = Pending(userId, start, end, total);
        r.MarkAsExpired();
        return r;
    }
}
