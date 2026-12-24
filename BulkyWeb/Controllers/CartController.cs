using BulkyBook.DataAccess.Repositiry.IRepository;
using BulkyBookWeb.Contracts;
using BulkyBooks.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BulkyBookWeb.Controllers
{
    /// <summary>The signed-in user's shopping cart. Every operation is limited to the caller's own items.</summary>
    [ApiController]
    [Route("api/cart")]
    [Authorize]
    public class CartController : ApiControllerBase
    {
        private const int MaxCount = 1000;

        private readonly IUnitOfWork _unitOfWork;

        public CartController(IUnitOfWork unitOfWork) => _unitOfWork = unitOfWork;

        [HttpGet(Name = "GetCart")]
        public ActionResult<CartResponse> Get()
        {
            if (CurrentUserId is not { } userId)
                return Unauthorized();

            var items = _unitOfWork.shoppingCart
                .GetAll(c => c.ApplicationUserId == userId, includeProperties: "Product")
                .OrderBy(c => c.Id)
                .Select(ToResponse)
                .ToList();

            return new CartResponse(items, Math.Round(items.Sum(i => i.LineTotal), 2));
        }

        /// <summary>Adds a book. If it is already in the cart the counts are added (up to 1000) and 200 is returned instead of 201.</summary>
        [HttpPost("items", Name = "AddCartItem")]
        public ActionResult<CartItemResponse> AddItem([FromBody] CartItemAddRequest request)
        {
            if (CurrentUserId is not { } userId)
                return Unauthorized();
            if (_unitOfWork.product.Get(p => p.Id == request.ProductId) is null)
                return ValidationProblem(new ValidationProblemDetails(
                    new Dictionary<string, string[]> { [nameof(CartItemAddRequest.ProductId)] = ["The book does not exist."] }));

            var existing = _unitOfWork.shoppingCart.Get(c => c.ApplicationUserId == userId && c.ProductId == request.ProductId, tracked: true);
            if (existing is not null)
            {
                existing.Count = Math.Min(MaxCount, existing.Count + request.Count);
                _unitOfWork.Save();
                return ToResponse(Load(existing.Id, userId)!);
            }

            var item = new ShoppingCart { ApplicationUserId = userId, ProductId = request.ProductId, Count = request.Count };
            _unitOfWork.shoppingCart.Add(item);
            _unitOfWork.Save();

            return CreatedAtRoute("GetCart", null, ToResponse(Load(item.Id, userId)!));
        }

        /// <summary>Sets the quantity of one of the caller's items. Use DELETE to remove it.</summary>
        [HttpPut("items/{id:int}", Name = "UpdateCartItem")]
        public ActionResult<CartItemResponse> UpdateItem(int id, [FromBody] CartItemUpdateRequest request)
        {
            if (CurrentUserId is not { } userId)
                return Unauthorized();

            var item = _unitOfWork.shoppingCart.Get(c => c.Id == id && c.ApplicationUserId == userId, tracked: true);
            if (item is null)
                return NotFound();

            item.Count = request.Count;
            _unitOfWork.Save();
            return ToResponse(Load(id, userId)!);
        }

        [HttpDelete("items/{id:int}", Name = "RemoveCartItem")]
        public IActionResult RemoveItem(int id)
        {
            if (CurrentUserId is not { } userId)
                return Unauthorized();

            var item = _unitOfWork.shoppingCart.Get(c => c.Id == id && c.ApplicationUserId == userId, tracked: true);
            if (item is null)
                return NotFound();

            _unitOfWork.shoppingCart.Remove(item);
            _unitOfWork.Save();
            return NoContent();
        }

        private ShoppingCart? Load(int id, string userId) =>
            _unitOfWork.shoppingCart.Get(c => c.Id == id && c.ApplicationUserId == userId, includeProperties: "Product");

        private static CartItemResponse ToResponse(ShoppingCart item)
        {
            var unitPrice = item.Count <= 50 ? item.Product.Price : item.Count <= 100 ? item.Product.Price50 : item.Product.Price100;
            return new CartItemResponse(
                item.Id, item.ProductId, item.Product.Title, item.Product.ImageUrl, item.Count, unitPrice, Math.Round(unitPrice * item.Count, 2));
        }
    }
}
