namespace ClaimsDesk.Shared.Auth;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Biller = "Biller";
    public const string Viewer = "Viewer";
    public static readonly string[] All = [Admin, Biller, Viewer];
}
