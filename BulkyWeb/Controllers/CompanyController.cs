using BulkyBook.DataAccess.Repositiry.IRepository;
using BulkyBookWeb.Contracts;
using BulkyBooks.DataAcces.Data;
using BulkyBooks.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BulkyBooksWeb.Controllers
{
    /// <summary>Business customers. Company data (address, phone) is private: Admin or Employee only, for reading and for writing.</summary>
    [ApiController]
    [Route("api/companies")]
    [Authorize(Policy = Policies.CatalogueManager)]
    public class CompanyController : BulkyBookWeb.Controllers.ApiControllerBase
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ApplicationDbContext _db;

        public CompanyController(IUnitOfWork unitOfWork, ApplicationDbContext db)
        {
            _unitOfWork = unitOfWork;
            _db = db;
        }

        [HttpGet(Name = "ListCompanies")]
        public ActionResult<PagedResponse<Company>> List([FromQuery] PageQuery paging)
        {
            var (items, total) = _unitOfWork.company.GetPage(c => c.Id, paging.Page, paging.PageSize);
            return new PagedResponse<Company>(items, paging.Page, paging.PageSize, total);
        }

        [HttpGet("{id:int}", Name = "GetCompany")]
        public ActionResult<Company> Get(int id)
        {
            var company = _unitOfWork.company.Get(c => c.Id == id);
            return company is null ? NotFound() : company;
        }

        [HttpPost(Name = "CreateCompany")]
        public ActionResult<Company> Create([FromBody] CompanyRequest request)
        {
            var company = new Company();
            Apply(request, company);
            _unitOfWork.company.Add(company);
            _unitOfWork.Save();
            return CreatedAtRoute("GetCompany", new { id = company.Id }, company);
        }

        [HttpPut("{id:int}", Name = "UpdateCompany")]
        public ActionResult<Company> Update(int id, [FromBody] CompanyRequest request)
        {
            var company = _unitOfWork.company.Get(c => c.Id == id, tracked: true);
            if (company is null)
                return NotFound();

            Apply(request, company);
            _unitOfWork.Save();
            return company;
        }

        [HttpDelete("{id:int}", Name = "DeleteCompany")]
        public IActionResult Delete(int id)
        {
            var company = _unitOfWork.company.Get(c => c.Id == id, tracked: true);
            if (company is null)
                return NotFound();

            if (_db.ApplicationUser.Any(u => u.CompanyId == id))
                return Conflict("The company is in use", "Users still belong to this company.");

            _unitOfWork.company.Remove(company);
            _unitOfWork.Save();

            return NoContent();
        }

        private static void Apply(CompanyRequest request, Company company)
        {
            company.Name = request.Name;
            company.StreetAddress = request.StreetAddress;
            company.City = request.City;
            company.State = request.State;
            company.PostalCode = request.PostalCode;
            company.PhoneNumber = request.PhoneNumber;
        }
    }
}
