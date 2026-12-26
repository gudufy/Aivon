using Aivon.Modules;
using Microsoft.Extensions.DependencyInjection;
namespace Aivon.Runtime;
public sealed class AivonModuleBuilder
{
    private readonly List<IAivonModule> _modules = [];
    public AivonModuleBuilder AddModule<TModule>() where TModule : class, IAivonModule, new() { _modules.Add(new TModule()); return this; }
    internal IReadOnlyList<IAivonModule> Build(IServiceCollection services)
    {
        var ordered = OrderModules(_modules);
        foreach (var module in ordered) { module.ConfigureServices(services); services.AddSingleton<IAivonModule>(module); }
        return ordered;
    }
    private static IReadOnlyList<IAivonModule> OrderModules(IReadOnlyCollection<IAivonModule> modules)
    {
        var byId = new Dictionary<string, IAivonModule>(StringComparer.OrdinalIgnoreCase);
        foreach (var module in modules) { var id = module.Descriptor.Id; if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("A module must have a non-empty ID."); if (!byId.TryAdd(id, module)) throw new InvalidOperationException($"Duplicate module ID '{id}'."); }
        var result = new List<IAivonModule>(modules.Count); var marks = new Dictionary<string, VisitMark>(StringComparer.OrdinalIgnoreCase);
        void Visit(string id)
        {
            if (!byId.TryGetValue(id, out var module)) throw new InvalidOperationException($"Module dependency '{id}' is not registered.");
            if (marks.TryGetValue(id, out var mark)) { if (mark == VisitMark.Visiting) throw new InvalidOperationException($"A module dependency cycle includes '{id}'."); if (mark == VisitMark.Visited) return; }
            marks[id] = VisitMark.Visiting;
            foreach (var dependency in module.Descriptor.DependsOn ?? []) Visit(dependency);
            marks[id] = VisitMark.Visited; result.Add(module);
        }
        foreach (var module in modules) Visit(module.Descriptor.Id);
        return result;
    }
    private enum VisitMark { Visiting, Visited }
}
