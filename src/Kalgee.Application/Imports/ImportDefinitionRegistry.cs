using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Importing;

namespace Kalgee.Application.Imports;

/// <summary>The definitions by entity. An entity without one (products until WB-1.4.1) is "not found".</summary>
public sealed class ImportDefinitionRegistry
{
    private readonly Dictionary<ImportEntity, IImportDefinition> _definitions;

    public ImportDefinitionRegistry(IEnumerable<IImportDefinition> definitions)
    {
        _definitions = definitions.ToDictionary(d => d.Entity);
    }

    /// <summary>The route name of an entity, which is also its permission module.</summary>
    public static string NameOf(ImportEntity entity) => ImportDefinitionExtensions.Key(entity.ToString());

    public IImportDefinition? Find(string? name) => _definitions.Values.FirstOrDefault(d => NameOf(d.Entity) == name);

    public IImportDefinition Get(string name) => Find(name) ?? throw new NotFoundException();

    public IImportDefinition Get(ImportEntity entity) => _definitions.GetValueOrDefault(entity) ?? throw new NotFoundException();
}
