using System.Reflection;
using Moq;

namespace SmartParking.Payment.Tests.BugRepro;

/// <summary>
/// Builds a handler/service through its public constructor, filling unknown dependencies with mocks,
/// so a fix that adds a new constructor dependency does not break compilation of the repro tests.
/// </summary>
internal static class BugReproFactory
{
    public static T Create<T>(params object[] known) where T : class
    {
        var ctor = typeof(T).GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        var args = ctor.GetParameters().Select(p => Resolve(p, known)).ToArray();
        return (T)ctor.Invoke(args);
    }

    private static object? Resolve(ParameterInfo p, object[] known)
    {
        var match = known.FirstOrDefault(k => p.ParameterType.IsInstanceOfType(k));
        if (match != null) return match;
        if (p.ParameterType.IsInterface)
        {
            var mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(p.ParameterType))!;
            return mock.Object;
        }
        if (p.HasDefaultValue) return p.DefaultValue;
        throw new InvalidOperationException($"BugRepro factory cannot resolve {p.ParameterType} for {p.Member.DeclaringType}");
    }
}
