using System.Reflection;
using Moq;

namespace SmartParking.Session.Tests.BugRepro;

/// <summary>
/// Builds a handler through its public constructor and fills unknown dependencies with loose mocks,
/// so a fix that adds a constructor dependency does not break compilation of the repro tests.
/// Every auto-created mock is returned so a test can look for calls made to a new collaborator.
/// </summary>
internal static class BugReproFactory
{
    public static (T Instance, List<Mock> AutoMocks) Create<T>(params object[] known) where T : class
    {
        var autoMocks = new List<Mock>();
        var ctor = typeof(T).GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        var args = ctor.GetParameters().Select(p => Resolve(p, known, autoMocks)).ToArray();
        return ((T)ctor.Invoke(args), autoMocks);
    }

    /// <summary>True when any recorded call on the mocks received <paramref name="id"/> as an argument or as a Guid property of an argument.</summary>
    public static bool AnyCallCarries(IEnumerable<Mock> mocks, Guid id) =>
        mocks.SelectMany(m => m.Invocations).SelectMany(i => i.Arguments).Any(a => Carries(a, id));

    private static bool Carries(object? arg, Guid id) =>
        arg switch
        {
            null => false,
            Guid g => g == id,
            string s => s == id.ToString(),
            _ => arg.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetIndexParameters().Length == 0 && (p.PropertyType == typeof(Guid) || p.PropertyType == typeof(Guid?)))
                .Any(p => Equals(p.GetValue(arg), id)),
        };

    private static object? Resolve(ParameterInfo p, object[] known, List<Mock> autoMocks)
    {
        var match = known.FirstOrDefault(k => p.ParameterType.IsInstanceOfType(k));
        if (match != null) return match;
        if (p.ParameterType.IsInterface)
        {
            var mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(p.ParameterType))!;
            autoMocks.Add(mock);
            return mock.Object;
        }
        if (p.HasDefaultValue) return p.DefaultValue;
        throw new InvalidOperationException($"BugRepro factory cannot resolve {p.ParameterType} for {p.Member.DeclaringType}");
    }
}
