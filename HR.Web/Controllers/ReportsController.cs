using System.Web.Mvc;
using HR.Web.Filters;
using HR.Web.Services;

namespace HR.Web.Controllers
{
    [TenantAuthorize(Roles = "Admin, SuperAdmin")]
    [RoleBasedAuthorization("Admin")]
    [ModuleAccess(RoleModuleCatalog.Reports)]
    public class ReportsController : Controller
    {
        // GET: Reports
        public ActionResult Index()
        {
            return View();
        }

        // GET: Reports/Create (redirect to Index to break redirect loop)
        public ActionResult Create()
        {
            return RedirectToAction("Index");
        }
    }
}