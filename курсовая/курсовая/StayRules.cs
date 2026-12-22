using System;

namespace курсовая
{
    internal static class StayRules
    {
        internal static int Nights(DateTime start, DateTime end)
        {
            if (start.Date < new DateTime(1753, 1, 1) || end.Date <= start.Date)
                throw new ArgumentException("Дата окончания должна быть позже даты начала. Период учитывается по дням.");
            return (end.Date - start.Date).Days;
        }
        internal static void ValidateNewStay(DateTime start, DateTime end, int guests, DateTime today)
        {
            Nights(start, end);
            if (start.Date < today.Date) throw new ArgumentException("Нельзя создать бронирование с заездом в прошлом.");
            if (guests < 1 || guests > 4) throw new ArgumentException("Количество гостей должно быть от 1 до 4.");
        }
        internal static bool Overlaps(DateTime aStart, DateTime aEnd, DateTime bStart, DateTime bEnd)
        {
            Nights(aStart, aEnd); Nights(bStart, bEnd);
            return aStart.Date < bEnd.Date && aEnd.Date > bStart.Date;
        }
        internal static int Capacity(int typeId)
        {
            if (typeId < 1 || typeId > 8) throw new ArgumentException("Неизвестный тип номера: проверьте справочник.");
            return (typeId - 1) % 4 + 1;
        }
        internal static string Reason(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0 || text.Length > 500)
                throw new ArgumentException("Укажите причину недоступности: от 1 до 500 символов.");
            return text;
        }
        internal static void ValidatePrice(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
                throw new ArgumentException("Цена не может быть отрицательной или некорректной.");
        }
        internal static double Total(double nightlyPrice, int nights, double optionsTotal)
        {
            ValidatePrice(nightlyPrice); ValidatePrice(optionsTotal);
            if (nights < 1) throw new ArgumentException("Проживание должно длиться минимум одну ночь.");
            double result = nightlyPrice * nights + optionsTotal;
            ValidatePrice(result);
            return result;
        }
    }
}
