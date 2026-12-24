using System.Net;
using System.Net.Http.Json;

namespace BulkyWeb.Tests;

/// <summary>Catalogue CRUD: products, categories and companies, with their paging, validation and role rules.</summary>
[Collection(ApiCollection.Name)]
public class CatalogueApiTests
{
    /// <summary>"Action": inserted by the first migration, so it exists in every database and no test deletes it.</summary>
    private const int SeededCategory = 1;

    private readonly SeededApiFixture _api;

    public CatalogueApiTests(SeededApiFixture api) => _api = api;

    // ---- reading is public and paged ----

    [Fact]
    public async Task Products_are_public_and_paged()
    {
        using var client = _api.Anonymous();

        var first = await client.GetFromJsonAsync<PagedDto<ProductDto>>("/api/products");
        Assert.True(first!.TotalCount >= 24);
        Assert.Equal(20, first.Items.Count);
        Assert.Equal((1, 20), (first.Page, first.PageSize));
        Assert.All(first.Items, p => Assert.False(string.IsNullOrEmpty(p.ImageUrl)));

        var second = await client.GetFromJsonAsync<PagedDto<ProductDto>>("/api/products?page=2&pageSize=20");
        Assert.NotEmpty(second!.Items);
        Assert.Empty(first.Items.Select(p => p.Id).Intersect(second.Items.Select(p => p.Id)));

        var small = await client.GetFromJsonAsync<PagedDto<ProductDto>>("/api/products?pageSize=5");
        Assert.Equal(5, small!.Items.Count);
        Assert.Equal(first.TotalCount, small.TotalCount);
    }

    [Theory]
    [InlineData("?pageSize=101")]
    [InlineData("?pageSize=0")]
    [InlineData("?page=0")]
    public async Task Paging_outside_its_limits_is_a_400_problem(string query)
    {
        using var client = _api.Anonymous();

        var response = await client.GetAsync("/api/products" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Products_can_be_filtered_by_category_and_read_one_by_one()
    {
        using var client = _api.Anonymous();
        var all = await client.GetFromJsonAsync<PagedDto<ProductDto>>("/api/products?pageSize=100");
        var categoryId = all!.Items.First(p => p.CategoryId is not null).CategoryId!.Value;

        var filtered = await client.GetFromJsonAsync<PagedDto<ProductDto>>($"/api/products?categoryId={categoryId}&pageSize=100");

        Assert.NotEmpty(filtered!.Items);
        Assert.All(filtered.Items, p => Assert.Equal(categoryId, p.CategoryId));

        var one = await client.GetFromJsonAsync<ProductDto>($"/api/products/{filtered.Items[0].Id}");
        Assert.Equal(filtered.Items[0].Title, one!.Title);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/products/999999")).StatusCode);
    }

    [Fact]
    public async Task Categories_are_public_and_companies_are_not()
    {
        using var anonymous = _api.Anonymous();
        using var customer = await _api.SignedInAsync("customer");
        using var employee = await _api.SignedInAsync("employee");

        var categories = await anonymous.GetFromJsonAsync<PagedDto<CategoryDto>>("/api/categories");
        Assert.True(categories!.TotalCount >= 6);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/companies")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/companies")).StatusCode);
        var companies = await employee.GetFromJsonAsync<PagedDto<CompanyDto>>("/api/companies");
        Assert.True(companies!.TotalCount >= 2, "the two sample companies exist");
    }

    // ---- products: create, update, delete ----

    [Fact]
    public async Task An_employee_creates_updates_and_deletes_a_product()
    {
        using var employee = await _api.SignedInAsync("employee");
        var title = "Test book " + Guid.NewGuid().ToString("N")[..8];

        var created = await employee.PostAsJsonAsync("/api/products", Product(title));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var product = await created.Content.ReadFromJsonAsync<ProductDto>();
        Assert.Equal($"/api/products/{product!.Id}", created.Headers.Location!.AbsolutePath);

        using var anonymous = _api.Anonymous();
        Assert.Equal(title, (await anonymous.GetFromJsonAsync<ProductDto>($"/api/products/{product.Id}"))!.Title);

        var updated = await employee.PutAsJsonAsync($"/api/products/{product.Id}", Product(title + " (2nd edition)", price: 12.5));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var after = await anonymous.GetFromJsonAsync<ProductDto>($"/api/products/{product.Id}");
        Assert.Equal(title + " (2nd edition)", after!.Title);
        Assert.Equal(12.5, after.Price);

        Assert.Equal(HttpStatusCode.NoContent, (await employee.DeleteAsync($"/api/products/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/products/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.DeleteAsync($"/api/products/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.PutAsJsonAsync($"/api/products/{product.Id}", Product(title))).StatusCode);
    }

    [Fact]
    public async Task Only_an_admin_or_an_employee_can_change_products()
    {
        using var anonymous = _api.Anonymous();
        using var customer = await _api.SignedInAsync("customer");
        using var company = await _api.SignedInAsync("company");
        var existing = (await anonymous.GetFromJsonAsync<PagedDto<ProductDto>>("/api/products"))!.Items[0];

        foreach (var (client, expected) in new[] { (anonymous, HttpStatusCode.Unauthorized), (customer, HttpStatusCode.Forbidden), (company, HttpStatusCode.Forbidden) })
        {
            Assert.Equal(expected, (await client.PostAsJsonAsync("/api/products", Product("Nope"))).StatusCode);
            Assert.Equal(expected, (await client.PutAsJsonAsync($"/api/products/{existing.Id}", Product("Nope"))).StatusCode);
            Assert.Equal(expected, (await client.DeleteAsync($"/api/products/{existing.Id}")).StatusCode);
        }

        Assert.Equal(existing.Title, (await anonymous.GetFromJsonAsync<ProductDto>($"/api/products/{existing.Id}"))!.Title);
    }

    [Theory]
    [InlineData("price", 0)]
    [InlineData("listPrice", 5000)]
    [InlineData("price50", -1)]
    public async Task Prices_outside_1_to_1000_are_rejected_with_the_field_name(string field, double value)
    {
        using var admin = await _api.SignedInAsync("admin");
        var body = new Dictionary<string, object?>(ProductBody("Priced book")) { [field] = value };

        var response = await admin.PostAsJsonAsync("/api/products", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDto>();
        Assert.Contains(problem!.Errors!.Keys, k => string.Equals(k, field, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://insecure.example.com/cover.png")]
    [InlineData("//evil.example.com/cover.png")]
    public async Task An_image_url_must_be_a_local_images_path_or_https(string imageUrl)
    {
        using var admin = await _api.SignedInAsync("admin");

        var response = await admin.PostAsJsonAsync("/api/products", Product("Unsafe cover", imageUrl: imageUrl));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_product_without_a_category_is_rejected_with_the_field_name()
    {
        using var admin = await _api.SignedInAsync("admin");

        var response = await admin.PostAsJsonAsync("/api/products", Product("No category", categoryId: null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDto>();
        Assert.Contains(problem!.Errors!.Keys, k => string.Equals(k, "categoryId", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_product_needs_an_existing_category()
    {
        using var admin = await _api.SignedInAsync("admin");

        var response = await admin.PostAsJsonAsync("/api/products", Product("Orphan", categoryId: 999_999));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_client_cannot_choose_the_id_of_a_new_product()
    {
        using var admin = await _api.SignedInAsync("admin");
        var body = new Dictionary<string, object?>(ProductBody("Chosen id")) { ["id"] = 1 };

        var created = await admin.PostAsJsonAsync("/api/products", body);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotEqual(1, (await created.Content.ReadFromJsonAsync<ProductDto>())!.Id);
    }

    // ---- categories ----

    [Fact]
    public async Task An_admin_creates_updates_and_deletes_a_category()
    {
        using var admin = await _api.SignedInAsync("admin");
        var name = "Poetry " + Guid.NewGuid().ToString("N")[..6];

        var created = await admin.PostAsJsonAsync("/api/categories", new { name, displayOrder = 20 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var category = await created.Content.ReadFromJsonAsync<CategoryDto>();

        var updated = await admin.PutAsJsonAsync($"/api/categories/{category!.Id}", new { name = name + "!", displayOrder = 21 });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(21, (await updated.Content.ReadFromJsonAsync<CategoryDto>())!.DisplayOrder);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/categories/{category.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/categories/{category.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_customer_cannot_change_categories_and_invalid_categories_are_rejected()
    {
        using var customer = await _api.SignedInAsync("customer");
        using var admin = await _api.SignedInAsync("admin");

        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PostAsJsonAsync("/api/categories", new { name = "X", displayOrder = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/categories", new { name = "", displayOrder = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/categories", new { name = "Fine", displayOrder = 0 })).StatusCode);
    }

    [Fact]
    public async Task A_category_that_books_use_cannot_be_deleted()
    {
        using var admin = await _api.SignedInAsync("admin");
        var anonymous = _api.Anonymous();
        var inUse = (await anonymous.GetFromJsonAsync<PagedDto<ProductDto>>("/api/products?pageSize=100"))!.Items.First(p => p.CategoryId is not null).CategoryId!.Value;

        var response = await admin.DeleteAsync($"/api/categories/{inUse}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/categories/{inUse}")).StatusCode);
    }

    // ---- companies ----

    [Fact]
    public async Task An_employee_creates_updates_and_deletes_a_company()
    {
        using var employee = await _api.SignedInAsync("employee");
        var name = "Test Books Ltd " + Guid.NewGuid().ToString("N")[..6];

        var created = await employee.PostAsJsonAsync("/api/companies", new { name, city = "Springfield", phoneNumber = "555-0199" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var company = await created.Content.ReadFromJsonAsync<CompanyDto>();

        var updated = await employee.PutAsJsonAsync($"/api/companies/{company!.Id}", new { name = name + " Inc", city = "Rivertown" });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(name + " Inc", (await employee.GetFromJsonAsync<CompanyDto>($"/api/companies/{company.Id}"))!.Name);

        Assert.Equal(HttpStatusCode.NoContent, (await employee.DeleteAsync($"/api/companies/{company.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync($"/api/companies/{company.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_company_that_still_has_users_cannot_be_deleted()
    {
        using var admin = await _api.SignedInAsync("admin");
        var created = await admin.PostAsJsonAsync("/api/companies", new { name = "Busy Books " + Guid.NewGuid().ToString("N")[..6] });
        var company = await created.Content.ReadFromJsonAsync<CompanyDto>();
        var username = "buyer-" + Guid.NewGuid().ToString("N")[..10];
        var register = await admin.PostAsJsonAsync("/api/authentication/register",
            new { email = username + ".com", username, password = "Sh0pper-Passw0rd!", role = "Company", name = "Buyer", companyId = company!.Id });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/companies/{company.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/companies/{company.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_company_without_a_name_is_rejected()
    {
        using var admin = await _api.SignedInAsync("admin");

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/companies", new { name = "" })).StatusCode);
    }

    // ---- the old RPC-style routes are gone ----

    [Theory]
    [InlineData("POST", "/api/Products/Create")]
    [InlineData("POST", "/api/Products/Update")]
    [InlineData("DELETE", "/api/Products/Delete?id=1")]
    [InlineData("DELETE", "/api/Cart/Pluse?id=1")]
    [InlineData("POST", "/api/Category/Update")]
    public async Task The_old_action_style_routes_no_longer_exist(string method, string path)
    {
        using var admin = await _api.SignedInAsync("admin");

        var response = await admin.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, $"{method} {path} returned {(int)response.StatusCode}");
    }

    private static Dictionary<string, object?> ProductBody(string title, double price = 20, int? categoryId = SeededCategory, string? imageUrl = "/images/covers/book-01.svg") => new()
    {
        ["title"] = title,
        ["description"] = "A test book.",
        ["isbn"] = "978-0-00-999999",
        ["author"] = "Test Author",
        ["listPrice"] = 25.0,
        ["price"] = price,
        ["price50"] = 18.0,
        ["price100"] = 15.0,
        ["categoryId"] = categoryId,
        ["imageUrl"] = imageUrl,
    };

    private static Dictionary<string, object?> Product(string title, double price = 20, int? categoryId = SeededCategory, string? imageUrl = "/images/covers/book-01.svg") =>
        ProductBody(title, price, categoryId, imageUrl);
}
