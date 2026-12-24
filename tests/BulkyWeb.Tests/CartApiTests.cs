using System.Net;
using System.Net.Http.Json;

namespace BulkyWeb.Tests;

/// <summary>The shopping cart: add, change, remove, tiered prices, and object-level access (nobody touches another user's items).</summary>
[Collection(ApiCollection.Name)]
public class CartApiTests
{
    private readonly SeededApiFixture _api;

    public CartApiTests(SeededApiFixture api) => _api = api;

    [Fact]
    public async Task The_cart_needs_a_signed_in_user()
    {
        using var client = _api.Anonymous();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/cart")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/cart/items", new { productId = 1, count = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/cart/items/1")).StatusCode);
    }

    [Fact]
    public async Task A_new_cart_is_empty()
    {
        using var shopper = await _api.NewCustomerAsync();

        var cart = await shopper.GetFromJsonAsync<CartDto>("/api/cart");

        Assert.Empty(cart!.Items);
        Assert.Equal(0, cart.OrderTotal);
    }

    [Fact]
    public async Task Adding_a_book_twice_adds_the_counts()
    {
        using var shopper = await _api.NewCustomerAsync();
        var product = await FirstProductAsync();

        var first = await shopper.PostAsJsonAsync("/api/cart/items", new { productId = product.Id, count = 2 });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var item = await first.Content.ReadFromJsonAsync<CartItemDto>();
        Assert.Equal((product.Id, 2, product.Title), (item!.ProductId, item.Count, item.Title));

        var again = await shopper.PostAsJsonAsync("/api/cart/items", new { productId = product.Id, count = 3 });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(5, (await again.Content.ReadFromJsonAsync<CartItemDto>())!.Count);

        var cart = await shopper.GetFromJsonAsync<CartDto>("/api/cart");
        var only = Assert.Single(cart!.Items);
        Assert.Equal(5, only.Count);
        Assert.Equal(only.LineTotal, cart.OrderTotal);
    }

    [Fact]
    public async Task The_price_per_copy_drops_at_51_and_at_101_copies()
    {
        using var shopper = await _api.NewCustomerAsync();
        var product = await FirstProductAsync();

        var added = await (await shopper.PostAsJsonAsync("/api/cart/items", new { productId = product.Id, count = 1 })).Content.ReadFromJsonAsync<CartItemDto>();
        var at1 = added!.UnitPrice;

        var at51 = await SetCountAsync(shopper, added.Id, 51);
        var at101 = await SetCountAsync(shopper, added.Id, 101);

        Assert.True(at51.UnitPrice < at1, "the 51+ price must be lower");
        Assert.True(at101.UnitPrice < at51.UnitPrice, "the 101+ price must be lower again");
        Assert.Equal(Math.Round(at101.UnitPrice * 101, 2), at101.LineTotal);
    }

    [Fact]
    public async Task An_item_is_removed_with_delete_and_a_second_delete_is_a_404()
    {
        using var shopper = await _api.NewCustomerAsync();
        var product = await FirstProductAsync();
        var item = await (await shopper.PostAsJsonAsync("/api/cart/items", new { productId = product.Id, count = 1 })).Content.ReadFromJsonAsync<CartItemDto>();

        Assert.Equal(HttpStatusCode.NoContent, (await shopper.DeleteAsync($"/api/cart/items/{item!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await shopper.DeleteAsync($"/api/cart/items/{item.Id}")).StatusCode);
        Assert.Empty((await shopper.GetFromJsonAsync<CartDto>("/api/cart"))!.Items);
    }

    [Fact]
    public async Task Nobody_can_read_change_or_remove_another_users_items()
    {
        using var owner = await _api.NewCustomerAsync();
        using var stranger = await _api.NewCustomerAsync();
        var product = await FirstProductAsync();
        var item = await (await owner.PostAsJsonAsync("/api/cart/items", new { productId = product.Id, count = 2 })).Content.ReadFromJsonAsync<CartItemDto>();

        Assert.Empty((await stranger.GetFromJsonAsync<CartDto>("/api/cart"))!.Items);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PutAsJsonAsync($"/api/cart/items/{item!.Id}", new { count = 99 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync($"/api/cart/items/{item.Id}")).StatusCode);

        var untouched = Assert.Single((await owner.GetFromJsonAsync<CartDto>("/api/cart"))!.Items);
        Assert.Equal(2, untouched.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1001)]
    public async Task A_quantity_outside_1_to_1000_is_a_400(int count)
    {
        using var shopper = await _api.NewCustomerAsync();
        var product = await FirstProductAsync();
        var item = await (await shopper.PostAsJsonAsync("/api/cart/items", new { productId = product.Id, count = 1 })).Content.ReadFromJsonAsync<CartItemDto>();

        Assert.Equal(HttpStatusCode.BadRequest, (await shopper.PostAsJsonAsync("/api/cart/items", new { productId = product.Id, count })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await shopper.PutAsJsonAsync($"/api/cart/items/{item!.Id}", new { count })).StatusCode);
    }

    [Fact]
    public async Task A_book_that_does_not_exist_cannot_be_added()
    {
        using var shopper = await _api.NewCustomerAsync();

        var response = await shopper.PostAsJsonAsync("/api/cart/items", new { productId = 999_999, count = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_book_in_a_cart_cannot_be_deleted_from_the_catalogue()
    {
        using var shopper = await _api.NewCustomerAsync();
        using var admin = await _api.SignedInAsync("admin");
        var created = await admin.PostAsJsonAsync("/api/products", new
        {
            title = "In a cart " + Guid.NewGuid().ToString("N")[..6], isbn = "978-0-00-888888", author = "A. Author",
            listPrice = 10, price = 9, price50 = 8, price100 = 7, categoryId = 1,
        });
        var product = await created.Content.ReadFromJsonAsync<ProductDto>();
        Assert.Equal(HttpStatusCode.Created, (await shopper.PostAsJsonAsync("/api/cart/items", new { productId = product!.Id, count = 1 })).StatusCode);

        var response = await admin.DeleteAsync($"/api/products/{product.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    private async Task<ProductDto> FirstProductAsync()
    {
        using var client = _api.Anonymous();
        return (await client.GetFromJsonAsync<PagedDto<ProductDto>>("/api/products"))!.Items[0];
    }

    private static async Task<CartItemDto> SetCountAsync(HttpClient client, int itemId, int count)
    {
        var response = await client.PutAsJsonAsync($"/api/cart/items/{itemId}", new { count });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CartItemDto>())!;
    }
}
