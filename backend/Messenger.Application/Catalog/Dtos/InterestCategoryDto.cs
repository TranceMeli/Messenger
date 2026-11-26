namespace Messenger.Application.Catalog.Dtos;

public sealed record InterestCategoryDto(int Id, string Key, string Name, IReadOnlyList<InterestDto> Interests);
