using BulkyBook.DataAccess.Repositiry.IRepository;
using BulkyBookWeb.Contracts;
using BulkyBooks.DataAcces.Data;
using BulkyBooks.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BulkyBooksWeb.Controllers
{
    /// <summary>Book categories. Reading is public (the storefront filters by category); changing them needs the Admin or Employee role.</summary>
    [ApiController]
    [Route("api/categories")]
    public class CategoryController : BulkyBookWeb.Controllers.ApiControllerBase
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ApplicationDbContext _db;

        public CategoryController(IUnitOfWork unitOfWork, ApplicationDbContext db)
        {
            _unitOfWork = unitOfWork;
            _db = db;
        }

        [HttpGet(Name = "ListCategories")]
        [AllowAnonymous]
        public ActionResult<PagedResponse<Category>> List([FromQuery] PageQuery paging)
        {
            var (items, total) = _unitOfWork.category.GetPage(c => c.DisplayOrder, paging.Page, paging.PageSize);
            return new PagedResponse<Category>(items, paging.Page, paging.PageSize, total);
        }

        [HttpGet("{id:int}", Name = "GetCategory")]
        [AllowAnonymous]
        public ActionResult<Category> Get(int id)
        {
            var category = _unitOfWork.category.Get(c => c.Id == id);
            return category is null ? NotFound() : category;
        }

        [HttpPost(Name = "CreateCategory")]
        [Authorize(Policy = Policies.CatalogueManager)]
        public ActionResult<Category> Create([FromBody] CategoryRequest request)
        {
            var category = new Category { Name = request.Name, DisplayOrder = request.DisplayOrder };
            _unitOfWork.category.Add(category);
            _unitOfWork.Save();
            return CreatedAtRoute("GetCategory", new { id = category.Id }, category);
        }

        [HttpPut("{id:int}", Name = "UpdateCategory")]
        [Authorize(Policy = Policies.CatalogueManager)]
        public ActionResult<Category> Update(int id, [FromBody] CategoryRequest request)
        {
            var category = _unitOfWork.category.Get(c => c.Id == id, tracked: true);
            if (category is null)
                return NotFound();

            category.Name = request.Name;
            category.DisplayOrder = request.DisplayOrder;
            _unitOfWork.Save();
            return category;
        }

        [HttpDelete("{id:int}", Name = "DeleteCategory")]
        [Authorize(Policy = Policies.CatalogueManager)]
        public IActionResult Delete(int id)
        {
            var category = _unitOfWork.category.Get(c => c.Id == id, tracked: true);
            if (category is null)
                return NotFound();

            // The database cascades deletes from a category to its books, so the API refuses while any book uses it.
            if (_db.Product.Any(p => p.CategoryId == id))
                return Conflict("The category is in use", "Books still use this category. Move or delete them first.");

            _unitOfWork.category.Remove(category);
            _unitOfWork.Save();

            return NoContent();
        }
    }
}
