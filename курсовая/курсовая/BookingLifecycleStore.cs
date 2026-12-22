using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace курсовая
{
    public sealed class BookingLifeRow
    {
        public int BookingId {get;set;} public int State {get;set;}
        public DateTime? ActualArrival {get;set;} public DateTime? ActualDeparture {get;set;}
        public double NightPrice {get;set;} public double OptionsTotal {get;set;} public int Nights {get;set;}
        public byte[] Version {get;set;}
    }
    public sealed class BookingStoredOption
    {public int OptionId {get;set;} public double Price {get;set;}}
    internal sealed class BookingSnapshot
    {
        internal int Id,RoomId,RoomNumber,BookingRoomId,Guests,RawStatus,BillId,BillCount;
        internal DateTime Start,End;internal double Total;
        internal string GuestName,GuestPhone;
        internal BookingLifeRow Life;
        internal int[] OptionIds;
        internal Dictionary<int,double> OptionPrices;
        internal bool IsLegacy {get{return Life==null;}}
        internal int State {get{return Life==null?(RawStatus==1?BookingLifeRules.Expected:RawStatus==2?BookingLifeRules.Canceled:0):Life.State;}}
        internal bool Matches(BookingSnapshot other)
        {
            return other!=null && Id==other.Id && RoomId==other.RoomId && BookingRoomId==other.BookingRoomId
                && Guests==other.Guests && RawStatus==other.RawStatus && Start==other.Start && End==other.End
                && BillId==other.BillId && BillCount==other.BillCount && Total==other.Total
                && new HashSet<int>(OptionIds).SetEquals(other.OptionIds)
                && IsLegacy==other.IsLegacy
                && (IsLegacy || (Life.Version.SequenceEqual(other.Life.Version)
                    && BookingLifeRules.SamePrices(OptionPrices,other.OptionPrices)));
        }
    }
    internal static class BookingLifecycleStore
    {
        private const string LifeSelect=@"SELECT bookingId AS BookingId,stateId AS State,actualArrival AS ActualArrival,
            actualDeparture AS ActualDeparture,nightPrice AS NightPrice,optionsTotal AS OptionsTotal,
            nightCount AS Nights,rowVersion AS Version FROM dbo.bookingLifecycle";
        internal static void EnsureStaff()
        {if(!UserSession.RoleId.HasValue)throw new UnauthorizedAccessException("Сначала войдите в систему.");}
        internal static void EnsureSchema(hotelSystemEntities1 c)
        {
            int ready=RoomAvailability.Store(c).ExecuteStoreQuery<int>(@"SELECT CASE WHEN
                OBJECT_ID(N'dbo.bookingLifecycle',N'U') IS NOT NULL
                AND COL_LENGTH(N'dbo.bookingLifecycle',N'rowVersion')=8
                AND OBJECT_ID(N'dbo.bookingOptionPrices',N'U') IS NOT NULL THEN 1 ELSE 0 END").Single();
            if(ready!=1)throw new InvalidOperationException("В этой базе не установлены этапы 4–5. Выполните SQL/01_Новые_брони_и_проживание.sql. Старые записи автоматически не переводятся в новую систему.");
        }
        internal static List<BookingLifeRow> List(hotelSystemEntities1 c)
        {EnsureSchema(c);return RoomAvailability.Store(c).ExecuteStoreQuery<BookingLifeRow>(LifeSelect).ToList();}
        internal static List<int> CheckedInRooms(hotelSystemEntities1 c)
        {
            EnsureSchema(c);
            return RoomAvailability.Store(c).ExecuteStoreQuery<int>(@"SELECT DISTINCT br.roomId
                FROM dbo.bookingRooms br JOIN dbo.bookingLifecycle l ON l.bookingId=br.bookingId
                WHERE l.stateId=2").ToList();
        }
        internal static BookingSnapshot Read(hotelSystemEntities1 c,int id)
        {
            EnsureSchema(c);
            var b=c.bookings.SingleOrDefault(x=>x.bookingId==id);
            if(b==null)throw new InvalidOperationException("Бронирование удалено. Обновите историю.");
            var links=c.bookingRooms.Where(x=>x.bookingId==id).ToList();
            if(links.Count!=1)throw new InvalidOperationException("Операция поддерживает бронь ровно одной комнаты. Эта запись доступна для просмотра в истории.");
            var br=links[0];var room=c.rooms.Single(r=>r.roomId==br.roomId);
            var bills=c.bills.Where(x=>x.bookingId==id).ToList();
            var life=RoomAvailability.Store(c).ExecuteStoreQuery<BookingLifeRow>(LifeSelect+" WHERE bookingId=@id",
                RoomAvailability.P("@id",SqlDbType.Int,id)).SingleOrDefault();
            var optionIds=c.bookingOptions.Where(x=>x.bookingId==id).Select(x=>x.optionId).ToArray();
            var prices=RoomAvailability.Store(c).ExecuteStoreQuery<BookingStoredOption>(
                "SELECT optionId AS OptionId,price AS Price FROM dbo.bookingOptionPrices WHERE bookingId=@id",
                RoomAvailability.P("@id",SqlDbType.Int,id)).ToDictionary(x=>x.OptionId,x=>x.Price);
            if(life!=null)
            {
                if((life.State==BookingLifeRules.Canceled?2:1)!=b.bookingStatusId)
                    throw new InvalidOperationException("Состояния бронирования не согласованы или изменились во время чтения. Обновите историю; если сообщение повторится, проверьте данные.");
                if(bills.Count!=1 || optionIds.Length!=optionIds.Distinct().Count()
                   || !new HashSet<int>(optionIds).SetEquals(prices.Keys))
                    throw new InvalidOperationException("Нарушена комплектность новой брони: проверьте счёт, услуги и сохранённые цены.");
            }
            return new BookingSnapshot{Id=id,RoomId=br.roomId,RoomNumber=room.roomNumber,BookingRoomId=br.bookingRoomId,
                Start=br.arrivingDate,End=br.departureDate,Guests=b.amountOfPeople,RawStatus=b.bookingStatusId,
                BillId=bills.Count==1?bills[0].billId:0,BillCount=bills.Count,Total=bills.Sum(x=>x.total),Life=life,
                GuestName=(b.clients.clientSurname+" "+b.clients.clientName+" "+b.clients.clientPatronomyc).Trim(),
                GuestPhone=b.clients.clientPhone,OptionIds=optionIds,OptionPrices=prices};
        }
        internal static BookingSnapshot Load(int id)
        {EnsureStaff();using(var c=new hotelSystemEntities1()){RoomAvailability.EnsureSchema(c);return Read(c,id);}}
        internal static void WriteOptions(hotelSystemEntities1 c,int id,IDictionary<int,double> prices)
        {
            RoomAvailability.Store(c).ExecuteStoreCommand("DELETE FROM dbo.bookingOptionPrices WHERE bookingId=@id",RoomAvailability.P("@id",SqlDbType.Int,id));
            foreach(var row in prices)
                RoomAvailability.Store(c).ExecuteStoreCommand(@"INSERT dbo.bookingOptionPrices(bookingId,optionId,price) VALUES(@id,@option,@price)",
                    RoomAvailability.P("@id",SqlDbType.Int,id),RoomAvailability.P("@option",SqlDbType.Int,row.Key),RoomAvailability.P("@price",SqlDbType.Float,row.Value));
        }
        internal static void InsertCreated(hotelSystemEntities1 c,int id,double nightPrice,int nights,IDictionary<int,double> prices)
        {
            RoomAvailability.Store(c).ExecuteStoreCommand(@"INSERT dbo.bookingLifecycle(bookingId,stateId,nightPrice,nightCount,optionsTotal)
                VALUES(@id,1,@price,@nights,@options)",RoomAvailability.P("@id",SqlDbType.Int,id),
                RoomAvailability.P("@price",SqlDbType.Float,nightPrice),RoomAvailability.P("@nights",SqlDbType.Int,nights),
                RoomAvailability.P("@options",SqlDbType.Float,prices.Values.Sum()));
            WriteOptions(c,id,prices);
        }
    }
}
