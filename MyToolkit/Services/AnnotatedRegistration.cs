using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace MyToolkit.Services;

/// <summary>Registers the class as a singleton, as <c>serviceType</c> when given. A new screen or helper then needs no edit to the registration file.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class SingletonAttribute(Type? serviceType = null) : Attribute
{
    public Type? ServiceType { get; } = serviceType;
}

/// <summary>Registers the class as transient (a fresh instance per resolve), as <c>serviceType</c> when given.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class TransientAttribute(Type? serviceType = null) : Attribute
{
    public Type? ServiceType { get; } = serviceType;
}

public static class AnnotatedRegistration
{
    /// <summary>Registers every <see cref="SingletonAttribute"/> / <see cref="TransientAttribute"/> class of the assemblies, in name order. Reflection over whole (untrimmed) assemblies only.</summary>
    public static IServiceCollection AddAnnotatedServices(this IServiceCollection services, params Assembly[] assemblies) => services.AddAnnotatedServices(assemblies.Distinct().SelectMany(a => a.GetTypes()));

    public static IServiceCollection AddAnnotatedServices(this IServiceCollection services, IEnumerable<Type> candidates)
    {
        var types = candidates.Where(t => t is { IsClass: true, IsAbstract: false }).OrderBy(t => t.FullName, StringComparer.Ordinal);

        foreach (var type in types)
        {
            var singleton = type.GetCustomAttribute<SingletonAttribute>(inherit: false);
            var transient = type.GetCustomAttribute<TransientAttribute>(inherit: false);
            if (singleton is null && transient is null)
                continue;

            if (singleton is not null && transient is not null)
                throw new InvalidOperationException($"{type.FullName} is marked both Singleton and Transient.");

            if (singleton is not null)
                services.AddSingleton(singleton.ServiceType ?? type, type);
            else
                services.AddTransient(transient!.ServiceType ?? type, type);
        }

        return services;
    }
}
