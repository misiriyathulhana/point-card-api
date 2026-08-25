
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Mvc;

namespace OfficeAttendance.Controllers
{
    public class HomeController : Controller
    {
        public ActionResult Index()
        {
            return View(); // This loads Index.cshtml from Views/Home
        }
    }
}