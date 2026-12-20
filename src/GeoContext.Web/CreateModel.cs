namespace GeoContext;

/// <summary>Данные формы ручного исследования и режима редактирования.</summary>
/// <param name="Rows">Доступные версии владельца.</param>
/// <param name="Editing">Редактируемая версия либо null при создании новой записи.</param>
/// <param name="EditError">Причина отказа в редактировании запрошенной версии.</param>
public sealed record CreateModel(Revision[] Rows, Revision? Editing, string? EditError);
