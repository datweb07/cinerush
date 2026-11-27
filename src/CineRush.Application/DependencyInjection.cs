using Microsoft.Extensions.DependencyInjection;

namespace CineRush.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Application use cases & validators will be registered here starting from Phase 2.
        return services;
    }
}
