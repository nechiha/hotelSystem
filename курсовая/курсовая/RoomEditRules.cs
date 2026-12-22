using System;
using System.Globalization;

namespace курсовая
{
    internal static class RoomEditRules
    {
        internal const int DescriptionMaxLength = 500;

        internal static int ParseRoomNumber(string text)
        {
            int number;
            if (!int.TryParse((text ?? "").Trim(), NumberStyles.None,
                CultureInfo.InvariantCulture, out number) || number <= 0)
                throw new ArgumentException("Номер комнаты должен быть положительным целым числом.");
            return number;
        }

        internal static int GetTypeId(int capacity, bool vip)
        {
            if (capacity < 1 || capacity > 4)
                throw new ArgumentException("Вместимость должна быть от 1 до 4 гостей.");
            return capacity + (vip ? 4 : 0);
        }

        internal static string NormalizeDescription(string text)
        {
            string result = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            if (result != null && result.Length > DescriptionMaxLength)
                throw new ArgumentException("Описание не должно превышать 500 символов.");
            return result;
        }

        internal static bool IsTypeChangeBlocked(int originalType, int newType,
            bool hasCurrentOrFutureBooking)
        {
            return originalType != newType && hasCurrentOrFutureBooking;
        }
    }
}
