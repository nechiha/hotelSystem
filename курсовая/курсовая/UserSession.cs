namespace курсовая
{
    // Проверка роли в текущем процессе. Не заменяет права доступа SQL Server.
    internal static class UserSession
    {
        internal static int? RoleId { get; set; }
        internal static bool CanManageRooms { get { return RoleId == 1; } }
    }
}
