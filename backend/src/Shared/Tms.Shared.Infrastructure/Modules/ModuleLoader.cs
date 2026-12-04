using System.Reflection;
using Microsoft.Extensions.Configuration;
using Tms.Shared.Abstractions.Modules;

namespace Tms.Shared.Infrastructure.Modules;

public static class ModuleLoader
{
    /// <summary>Loads Tms.Modules.*.dll from the app folder and instantiates enabled IModule types.</summary>
    public static IReadOnlyList<IModule> Load(IConfiguration configuration)
    {
        var loaded = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic)
            .GroupBy(a => a.GetName().Name ?? "").ToDictionary(g => g.Key, g => g.First());
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, "Tms.Modules.*.dll"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (!loaded.ContainsKey(name))
                loaded[name] = AppDomain.CurrentDomain.Load(AssemblyName.GetAssemblyName(file));
        }

        return loaded.Values
            .Where(a => a.GetName().Name?.StartsWith("Tms.Modules.", StringComparison.Ordinal) == true)
            .SelectMany(a => a.GetTypes())
            .Where(t => typeof(IModule).IsAssignableFrom(t) && t is { IsInterface: false, IsAbstract: false })
            .Select(t => (IModule)Activator.CreateInstance(t)!)
            .Where(m => configuration.GetValue($"Modules:{m.Name}:Enabled", true))
            .OrderBy(m => m.Name)
            .ToList();
    }

    /// <summary>Adds optional module.{name}.json files (Inflow convention) to configuration.</summary>
    public static void AddModuleConfiguration(IConfigurationBuilder builder, string contentRoot)
    {
        foreach (var file in Directory.GetFiles(contentRoot, "module.*.json").OrderBy(f => f))
            builder.AddJsonFile(file, optional: true, reloadOnChange: false);
    }
}
