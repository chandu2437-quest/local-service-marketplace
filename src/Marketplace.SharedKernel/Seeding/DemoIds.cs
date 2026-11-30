namespace Marketplace.SharedKernel.Seeding;

/// <summary>Fixed ids of the fictional sandbox data, shared so module seeders can link rows.</summary>
public static class DemoIds
{
    public static class Users
    {
        public static readonly Guid Admin = new("00000000-0000-4000-a000-000000000001");
        public static readonly Guid Support = new("00000000-0000-4000-a000-000000000002");
        public static readonly Guid Consumer = new("00000000-0000-4000-a000-000000000003");
        public static readonly Guid SparkleOwner = new("00000000-0000-4000-a000-000000000004");
        public static readonly Guid SparkleStaff = new("00000000-0000-4000-a000-000000000005");
        public static readonly Guid LoneStarOwner = new("00000000-0000-4000-a000-000000000006");
        public static readonly Guid MariaOwner = new("00000000-0000-4000-a000-000000000007");
    }

    public static class Providers
    {
        public static readonly Guid SparkleCleaning = new("00000000-0000-4000-b000-000000000001");
        public static readonly Guid LoneStarDetailing = new("00000000-0000-4000-b000-000000000002");
        public static readonly Guid MariaCleaning = new("00000000-0000-4000-b000-000000000003");
    }

    /// <summary>Sample accounts use this reserved, non-routable email domain.</summary>
    public const string DemoEmailSuffix = "@sandbox.example";
}
