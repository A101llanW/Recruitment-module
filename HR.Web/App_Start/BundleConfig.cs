using System.Web;
using System.Web.Optimization;

namespace HR.Web
{
    public class BundleConfig
    {
        public static void RegisterBundles(BundleCollection bundles)
        {
            var validationBundle = new ScriptBundle("~/bundles/jqueryval");
            validationBundle.Include("~/Scripts/jquery.validate.min.js", "~/Scripts/jquery.validate.unobtrusive.min.js");
            bundles.Add(validationBundle);
        }
    }
}










































