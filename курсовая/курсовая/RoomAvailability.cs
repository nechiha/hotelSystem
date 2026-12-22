using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity.Infrastructure;
using System.Data.Objects;
using System.Data.SqlClient;
using System.Linq;

namespace курсовая
{
    internal static class RoomAvailability
    {
        internal static ObjectContext Store(hotelSystemEntities1 c)
        { return ((IObjectContextAdapter)c).ObjectContext; }
        internal static SqlParameter P(string name, SqlDbType type, object value, int size = 0)
        {
            var p = new SqlParameter(name, type) { Value = value ?? DBNull.Value };
            if (size > 0) p.Size = size;
            return p;
        }
        internal static void EnsureSchema(hotelSystemEntities1 c)
        {
            int ready = Store(c).ExecuteStoreQuery<int>(@"SELECT CASE WHEN
                OBJECT_ID(N'dbo.roomUnavailablePeriods', N'U') IS NOT NULL
                AND COL_LENGTH(N'dbo.roomUnavailablePeriods', N'rowVersion') = 8
                AND COL_LENGTH(N'dbo.roomUnavailablePeriods', N'reason') = 1000
                THEN 1 ELSE 0 END").Single();
            if (ready != 1) throw new InvalidOperationException(
                "В этой базе не установлен этап 2. Выполните SQL/01_Добавить_периоды.sql в базе, указанной в App.config. Поиск и бронирование без проверки недоступности запрещены.");
            BookingLifecycleStore.EnsureSchema(c);
        }
        // Все новые операции записи одной комнаты используют один и тот же порядок:
        // транзакция -> блокировка строки rooms -> проверки -> запись -> COMMIT.
        internal static void LockRoom(hotelSystemEntities1 c, int roomId, System.Data.Common.DbTransaction transaction)
        {
            if (transaction == null || !ReferenceEquals(transaction.Connection, Store(c).Connection))
                throw new InvalidOperationException("Блокировку комнаты нужно выполнять внутри транзакции.");
            var ids = Store(c).ExecuteStoreQuery<int>(
                "SELECT roomId FROM dbo.rooms WITH (UPDLOCK, HOLDLOCK) WHERE roomId=@room",
                P("@room", SqlDbType.Int, roomId)).ToList();
            if (ids.Count != 1) throw new InvalidOperationException("Номер не найден. Обновите список.");
        }
        internal static List<int> BookedIds(hotelSystemEntities1 c, DateTime start, DateTime end, int roomId = 0, int excludeBookingId = 0)
        {
            StayRules.Nights(start,end);EnsureSchema(c);
            // Нет lifecycle — прежняя логика, без изменения старых записей.
            // Проживающий после наступления дня выезда блокирует будущие даты до отметки выезда.
            return Store(c).ExecuteStoreQuery<int>(@"SELECT DISTINCT br.roomId
                FROM dbo.bookingRooms br JOIN dbo.bookings b ON b.bookingId=br.bookingId
                LEFT JOIN dbo.bookingLifecycle l ON l.bookingId=br.bookingId
                WHERE b.bookingStatusId=1 AND (@room=0 OR br.roomId=@room) AND br.bookingId<>@exclude
                AND (
                    ((l.bookingId IS NULL OR l.stateId IN (1,2))
                     AND CAST(br.arrivingDate AS date)<@end AND CAST(br.departureDate AS date)>@start)
                    OR (l.stateId=2 AND CAST(br.departureDate AS date)<=@today AND @end>@today)
                    OR (l.stateId=3 AND CAST(l.actualDeparture AS date)>CAST(l.actualArrival AS date)
                        AND CAST(l.actualArrival AS date)<@end AND CAST(l.actualDeparture AS date)>@start)
                )",
                P("@room",SqlDbType.Int,roomId),P("@exclude",SqlDbType.Int,excludeBookingId),
                P("@start",SqlDbType.Date,start.Date),P("@end",SqlDbType.Date,end.Date),P("@today",SqlDbType.Date,DateTime.Today)).ToList();
        }
        internal static List<int> BlockedIds(hotelSystemEntities1 c, DateTime start, DateTime end, int roomId = 0, int excludePeriodId = 0)
        {
            StayRules.Nights(start, end); EnsureSchema(c);
            return Store(c).ExecuteStoreQuery<int>(@"SELECT DISTINCT roomId FROM dbo.roomUnavailablePeriods
                WHERE isCanceled=0 AND (@room=0 OR roomId=@room) AND periodId<>@exclude
                AND startDate<@end AND endDate>@start",
                P("@room",SqlDbType.Int,roomId),P("@exclude",SqlDbType.Int,excludePeriodId),
                P("@start",SqlDbType.Date,start.Date),P("@end",SqlDbType.Date,end.Date)).ToList();
        }
        internal static void EnsureAvailable(hotelSystemEntities1 c, int roomId, DateTime start, DateTime end, int excludeBookingId = 0)
        {
            if (BookedIds(c,start,end,roomId,excludeBookingId).Any())
                throw new InvalidOperationException("Номер занят бронью или ещё не оформлен фактический выезд гостя. Обновите поиск и проверьте историю.");
            if (BlockedIds(c,start,end,roomId).Any())
                throw new InvalidOperationException("Номер недоступен на часть выбранного периода (ремонт или другая причина). Обновите поиск.");
        }
        internal static Dictionary<int,double> ActivePrices(hotelSystemEntities1 c)
        {
            var active = c.rates.Where(r=>r.isActive).Select(r=>r.rateId).ToList();
            if (active.Count != 1) throw new InvalidOperationException("Для расчёта стоимости должен быть выбран ровно один активный тариф.");
            int id=active[0];
            var prices=c.rateForRoomTypes.Where(r=>r.rateId==id).ToList();
            if (prices.GroupBy(r=>r.typeId).Any(g=>g.Count()!=1))
                throw new InvalidOperationException("В активном тарифе есть повторяющиеся цены одного типа номера.");
            foreach(var p in prices) StayRules.ValidatePrice(p.price);
            return prices.ToDictionary(r=>r.typeId,r=>r.price);
        }
        internal static double NightPrice(hotelSystemEntities1 c, int typeId)
        {
            double price;
            if (!ActivePrices(c).TryGetValue(typeId,out price))
                throw new InvalidOperationException("В активном тарифе не задана цена для этого типа номера.");
            return price;
        }
        internal static List<AvailableRoomRow> Search(DateTime start, DateTime end, int guests)
        {
            StayRules.ValidateNewStay(start,end,guests,DateTime.Today);
            using(var c=new hotelSystemEntities1())
            {
                EnsureSchema(c);
                var busy=new HashSet<int>(BookedIds(c,start,end));
                busy.UnionWith(BlockedIds(c,start,end));
                var prices=ActivePrices(c); int nights=StayRules.Nights(start,end);
                var data=(from r in c.rooms join t in c.roomTypes on r.typeId equals t.typeId
                          select new {r.roomId,r.roomNumber,r.roomFloor,r.roomDescription,r.roomImage,r.typeId,t.typeName}).ToList();
                var result=new List<AvailableRoomRow>();
                foreach(var r in data.OrderBy(r=>r.roomNumber))
                {
                    if (busy.Contains(r.roomId) || StayRules.Capacity(r.typeId)<guests) continue;
                    double price; bool priced=prices.TryGetValue(r.typeId,out price);
                    result.Add(new AvailableRoomRow {roomId=r.roomId,roomNumber=r.roomNumber,roomFloor=r.roomFloor,
                        roomDescription=r.roomDescription,roomImage=r.roomImage,typeId=r.typeId,typeName=r.typeName,
                        price=price,canBook=priced,priceText=priced?price.ToString("0.00")+" ₽ / ночь":"Цена не настроена",
                        totalText=priced?StayRules.Total(price,nights,0).ToString("0.00")+" ₽ за "+nights+" ноч. (без услуг)":"Бронирование недоступно"});
                }
                return result;
            }
        }
    }
    public sealed class AvailableRoomRow
    {
        public int roomId {get;set;} public int roomNumber {get;set;} public int roomFloor {get;set;}
        public int typeId {get;set;} public string typeName {get;set;}
        public string roomImage {get;set;} public string roomDescription {get;set;}
        public double price {get;set;} public bool canBook {get;set;}
        public string priceText {get;set;} public string totalText {get;set;}
    }
}
