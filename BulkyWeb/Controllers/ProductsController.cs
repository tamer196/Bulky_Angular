using BulkyBook.DataAccess.Repositiry.IRepository;
using BulkyBook.Models;
using BulkyBookWeb.Contracts;
using BulkyBooks.DataAcces.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BulkyBookWeb.Controllers
{
    /// <summary>The book catalogue. Reading is public; changing it needs the Admin or Employee role.</summary>
    [ApiController]
    [Route("api/products")]
    public class ProductsController : ApiControllerBase
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ApplicationDbContext _db;

        public ProductsController(IUnitOfWork unitOfWork, ApplicationDbContext db)
        {
            _unitOfWork = unitOfWork;
            _db = db;
        }

        /// <summary>Lists books, paged, optionally of one category.</summary>
        [HttpGet(Name = "ListProducts")]
        [AllowAnonymous]
        public ActionResult<PagedResponse<Product>> List([FromQuery] PageQuery paging, [FromQuery] int? categoryId)
        {
            var (items, total) = _unitOfWork.product.GetPage(
                p => p.Id, paging.Page, paging.PageSize,
                categoryId is null ? null : p => p.CategoryId == categoryId,
                includeProperties: "Category");
            return new PagedResponse<Product>(items, paging.Page, paging.PageSize, total);
        }

        [HttpGet("{id:int}", Name = "GetProduct")]
        [AllowAnonymous]
        public ActionResult<Product> Get(int id)
        {
            var product = _unitOfWork.product.Get(p => p.Id == id, includeProperties: "Category");
            return product is null ? NotFound() : product;
        }

        [HttpPost(Name = "CreateProduct")]
        [Authorize(Policy = Policies.CatalogueManager)]
        public ActionResult<Product> Create([FromBody] ProductRequest request)
        {
            if (!CategoryExists(request.CategoryId))
                return CategoryNotFound();

            var product = new Product();
            Apply(request, product);
            _unitOfWork.product.Add(product);
            _unitOfWork.Save();

            return CreatedAtRoute("GetProduct", new { id = product.Id }, product);
        }

        [HttpPut("{id:int}", Name = "UpdateProduct")]
        [Authorize(Policy = Policies.CatalogueManager)]
        public ActionResult<Product> Update(int id, [FromBody] ProductRequest request)
        {
            var product = _unitOfWork.product.Get(p => p.Id == id, tracked: true);
            if (product is null)
                return NotFound();
            if (!CategoryExists(request.CategoryId))
                return CategoryNotFound();

            Apply(request, product);
            _unitOfWork.Save();

            return product;
        }

        [HttpDelete("{id:int}", Name = "DeleteProduct")]
        [Authorize(Policy = Policies.CatalogueManager)]
        public IActionResult Delete(int id)
        {
            var product = _unitOfWork.product.Get(p => p.Id == id, tracked: true);
            if (product is null)
                return NotFound();

            // The database cascades deletes from a book to cart items and order lines, which would silently destroy order history.
            if (_db.ShoppingCart.Any(c => c.ProductId == id) || _db.OrderDetail.Any(d => d.ProductId == id))
                return Conflict("The book is in use", "The book is in a cart or on an order and cannot be deleted.");

            _unitOfWork.product.Remove(product);
            _unitOfWork.Save();

            return NoContent();
        }

        private bool CategoryExists(int? categoryId) =>
            categoryId is not null && _unitOfWork.category.Get(c => c.Id == categoryId) is not null;

        private ActionResult CategoryNotFound() =>
            ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { [nameof(ProductRequest.CategoryId)] = ["The category does not exist."] }));

        private static void Apply(ProductRequest request, Product product)
        {
            product.Title = request.Title;
            product.Description = request.Description ?? "";
            product.ISBN = request.ISBN;
            product.Author = request.Author;
            product.ListPrice = request.ListPrice;
            product.Price = request.Price;
            product.Price50 = request.Price50;
            product.Price100 = request.Price100;
            product.CategoryId = request.CategoryId;
            product.ImageUrl = request.ImageUrl ?? product.ImageUrl ?? "";
        }
    }
}
