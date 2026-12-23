using System.Data.Entity.Migrations;

namespace HR.Web.Migrations
{
    internal sealed class Configuration : DbMigrationsConfiguration<HR.Web.Data.HrContext>
    {
        public Configuration()
        {
            // Safety: use explicit reviewed migrations only.
            AutomaticMigrationsEnabled = false;
            AutomaticMigrationDataLossAllowed = false;
        }

        protected override void Seed(HR.Web.Data.HrContext context)
        {
            // Seed method left intentionally empty; schema/data changes use SQL scripts (see Docs/DEV_TOOLS.md).
        }
    }
}
