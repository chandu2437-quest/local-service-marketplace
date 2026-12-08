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
        public static readonly Guid TrinityOwner = new("00000000-0000-4000-a000-000000000008");
        public static readonly Guid CarefulOwner = new("00000000-0000-4000-a000-000000000009");
        public static readonly Guid KitchenOwner = new("00000000-0000-4000-a000-00000000000a");
        public static readonly Guid MasalaOwner = new("00000000-0000-4000-a000-00000000000b");
        public static readonly Guid GoldenHourOwner = new("00000000-0000-4000-a000-00000000000c");
        public static readonly Guid BluebonnetOwner = new("00000000-0000-4000-a000-00000000000d");
    }

    public static class Providers
    {
        public static readonly Guid SparkleCleaning = new("00000000-0000-4000-b000-000000000001");
        public static readonly Guid LoneStarDetailing = new("00000000-0000-4000-b000-000000000002");
        public static readonly Guid MariaCleaning = new("00000000-0000-4000-b000-000000000003");
        public static readonly Guid TrinityMovers = new("00000000-0000-4000-b000-000000000004");
        public static readonly Guid CarefulMoving = new("00000000-0000-4000-b000-000000000005");
        public static readonly Guid CateringKitchen = new("00000000-0000-4000-b000-000000000006");
        public static readonly Guid MasalaCatering = new("00000000-0000-4000-b000-000000000007");
        public static readonly Guid GoldenHourPhoto = new("00000000-0000-4000-b000-000000000008");
        public static readonly Guid BluebonnetPhoto = new("00000000-0000-4000-b000-000000000009");

        /// <summary>Every sample business, so seeders that give each one hours or payouts cannot miss a new one.</summary>
        public static readonly IReadOnlyList<Guid> All =
        [
            SparkleCleaning, LoneStarDetailing, MariaCleaning, TrinityMovers, CarefulMoving, CateringKitchen, MasalaCatering,
            GoldenHourPhoto, BluebonnetPhoto,
        ];
    }

    /// <summary>Sample accounts use this reserved, non-routable email domain.</summary>
    public const string DemoEmailSuffix = "@sandbox.example";
}
