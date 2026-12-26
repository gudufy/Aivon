using Microsoft.Extensions.DependencyInjection;
namespace Aivon.Modules;
public sealed record AivonModuleDescriptor(string Id, IReadOnlyCollection<string>? DependsOn = null);
public interface IAivonModule
{
    AivonModuleDescriptor Descriptor { get; }
    void ConfigureServices(IServiceCollection services);
    ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken);
}
