namespace BulkyWeb.Tests;

// The shapes of the API responses, as the tests read them.
public sealed record PagedDto<T>(List<T> Items, int Page, int PageSize, int TotalCount);

public sealed record ProductDto(int Id, string Title, string Author, string ISBN, double Price, string? ImageUrl, int? CategoryId);

public sealed record CategoryDto(int Id, string Name, int DisplayOrder);

public sealed record CompanyDto(int Id, string Name);

public sealed record RoleDto(string Id, string Name);

public sealed record CartDto(List<CartItemDto> Items, double OrderTotal);

public sealed record CartItemDto(int Id, int ProductId, string Title, int Count, double UnitPrice, double LineTotal);

public sealed record ProblemDto(string? Title, int? Status, string? Detail, Dictionary<string, string[]>? Errors);
