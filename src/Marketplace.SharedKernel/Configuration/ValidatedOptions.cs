using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.SharedKernel.Configuration;

/// <summary>Records that an options type is bound to a configuration section.</summary>
public sealed record OptionsRegistration(Type OptionsType, string Section);

public static class ValidatedOptionsExtensions
{
    /// <summary>
    /// The only supported way to register configuration. Binds <typeparamref name="TOptions"/>
    /// to <paramref name="section"/>, validates its data annotations at startup (the host
    /// refuses to start when a value is missing or invalid) and registers it with the
    /// build-time verifier so every environment is checked.
    /// Inject as <c>IOptions&lt;TOptions&gt;</c>; never read <c>IConfiguration</c> directly.
    /// </summary>
    public static IServiceCollection AddValidatedOptions<TOptions>(this IServiceCollection services, string section)
        where TOptions : class
    {
        services.AddOptions<TOptions>()
            .BindConfiguration(section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton(new OptionsRegistration(typeof(TOptions), section));
        return services;
    }

    public static IReadOnlyList<OptionsRegistration> GetOptionsRegistrations(this IServiceCollection services) =>
        [.. services
            .Where(d => d.ServiceType == typeof(OptionsRegistration) && d.ImplementationInstance is not null)
            .Select(d => (OptionsRegistration)d.ImplementationInstance!)];
}
