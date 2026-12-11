using System.Reflection;

namespace AutoTrade.Application.Constants;

public static class Permissions
{
    public static class Users
    {
        public const string Read = "Permissions.Users.Read";
        public const string Create = "Permissions.Users.Create";
        public const string Update = "Permissions.Users.Update";
        public const string Delete = "Permissions.Users.Delete";
    }

    public static class VehicleBrands
    {
        public const string Read = "Permissions.VehicleBrands.Read";
        public const string Create = "Permissions.VehicleBrands.Create";
        public const string Update = "Permissions.VehicleBrands.Update";
        public const string Delete = "Permissions.VehicleBrands.Delete";
    }

    public static class Roles
    {
        public const string Read = "Permissions.Roles.Read";
        public const string Create = "Permissions.Roles.Create";
        public const string Update = "Permissions.Roles.Update";
        public const string Delete = "Permissions.Roles.Delete";
        public const string Assign = "Permissions.Roles.Assign";
    }

    // Yukarıdaki tüm iç sınıflardaki sabitleri otomatik toplar.
    public static List<string> GetAllPermissions()
    {
        return typeof(Permissions)
            .GetNestedTypes(BindingFlags.Public)
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();
    }
}