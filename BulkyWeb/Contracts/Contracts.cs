using System.ComponentModel.DataAnnotations;

namespace BulkyBookWeb.Contracts
{
    /// <summary>Authorization policy names.</summary>
    public static class Policies
    {
        /// <summary>Admin or Employee: may change the catalogue (products, categories, companies).</summary>
        public const string CatalogueManager = "CatalogueManager";
    }

    /// <summary>Page and page size of a list request. Lists are always paged (at most 100 rows).</summary>
    public sealed class PageQuery
    {
        public const int MaxPageSize = 100;

        [Range(1, 100_000)]
        public int Page { get; set; } = 1;

        [Range(1, MaxPageSize)]
        public int PageSize { get; set; } = 20;
    }

    public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

    public sealed class ProductRequest
    {
        [Required, StringLength(200)]
        public string Title { get; set; } = "";

        [StringLength(4000)]
        public string? Description { get; set; }

        [Required, StringLength(32)]
        public string ISBN { get; set; } = "";

        [Required, StringLength(200)]
        public string Author { get; set; } = "";

        [Range(1, 1000)]
        public double ListPrice { get; set; }

        [Range(1, 1000)]
        public double Price { get; set; }

        [Range(1, 1000)]
        public double Price50 { get; set; }

        [Range(1, 1000)]
        public double Price100 { get; set; }

        /// <summary>Required: the database column does not allow NULL.</summary>
        [Required]
        public int? CategoryId { get; set; }

        /// <summary>A path on this API ("/images/...") or an https URL. Anything else (for example javascript:) is rejected.</summary>
        [StringLength(500), RegularExpression(@"^(/images/[A-Za-z0-9._\-/]+|https://[^\s]+)$", ErrorMessage = "ImageUrl must be a path starting with /images/ or an https URL.")]
        public string? ImageUrl { get; set; }
    }

    public sealed class CategoryRequest
    {
        [Required, StringLength(100)]
        public string Name { get; set; } = "";

        [Range(1, 1000)]
        public int DisplayOrder { get; set; }
    }

    public sealed class CompanyRequest
    {
        [Required, StringLength(200)]
        public string Name { get; set; } = "";

        [StringLength(200)]
        public string? StreetAddress { get; set; }

        [StringLength(100)]
        public string? City { get; set; }

        [StringLength(100)]
        public string? State { get; set; }

        [StringLength(20)]
        public string? PostalCode { get; set; }

        [StringLength(30)]
        public string? PhoneNumber { get; set; }
    }

    public sealed class RoleRequest
    {
        [Required, StringLength(50, MinimumLength = 2)]
        public string Name { get; set; } = "";
    }

    public sealed record RoleResponse(string Id, string Name);

    public sealed class CartItemAddRequest
    {
        [Range(1, int.MaxValue)]
        public int ProductId { get; set; }

        [Range(1, 1000)]
        public int Count { get; set; } = 1;
    }

    public sealed class CartItemUpdateRequest
    {
        [Range(1, 1000)]
        public int Count { get; set; }
    }

    public sealed record CartItemResponse(int Id, int ProductId, string Title, string? ImageUrl, int Count, double UnitPrice, double LineTotal);

    public sealed record CartResponse(IReadOnlyList<CartItemResponse> Items, double OrderTotal);

    public sealed record LoginResponse(string Token, DateTime Expiration);

    public sealed record RegisterResponse(string UserName, string Role);
}
