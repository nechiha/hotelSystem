using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace курсовая
{
    public sealed class RoomPeriodRow
    {
        public int Id {get;set;} public int RoomId {get;set;}
        public DateTime StartDate {get;set;} public DateTime EndDate {get;set;}
        public string Reason {get;set;} public bool IsCanceled {get;set;}
        public byte[] Version {get;set;} public DateTime CreatedAt {get;set;}
        public string State {get {return IsCanceled?"Отменён":EndDate<=DateTime.Today?"Завершён":StartDate>DateTime.Today?"Предстоящий":"Действует";}}
    }
    internal static class RoomPeriodService
    {
        private const string SelectRows=@"SELECT periodId AS Id,roomId AS RoomId,startDate AS StartDate,
            endDate AS EndDate,reason AS Reason,isCanceled AS IsCanceled,rowVersion AS Version,createdAt AS CreatedAt
            FROM dbo.roomUnavailablePeriods";
        private static void Access()
        {
            if(!UserSession.CanManageRooms) throw new UnauthorizedAccessException("Периодами недоступности управляет только администратор.");
        }
        internal static List<RoomPeriodRow> List(int roomId)
        {
            Access();
            using(var c=new hotelSystemEntities1())
            {
                RoomAvailability.EnsureSchema(c);
                return RoomAvailability.Store(c).ExecuteStoreQuery<RoomPeriodRow>(SelectRows+
                    " WHERE roomId=@room ORDER BY startDate DESC,periodId DESC",
                    RoomAvailability.P("@room",SqlDbType.Int,roomId)).ToList();
            }
        }
        private static RoomPeriodRow ReadCurrent(hotelSystemEntities1 c,int roomId,RoomPeriodRow original)
        {
            var row=RoomAvailability.Store(c).ExecuteStoreQuery<RoomPeriodRow>(SelectRows+
                " WHERE roomId=@room AND periodId=@id",RoomAvailability.P("@room",SqlDbType.Int,roomId),
                RoomAvailability.P("@id",SqlDbType.Int,original.Id)).SingleOrDefault();
            if(row==null || original.Version==null || !row.Version.SequenceEqual(original.Version))
                throw new InvalidOperationException("Период уже изменён. Обновите список и выберите его заново.");
            if(row.IsCanceled || row.EndDate<=DateTime.Today)
                throw new InvalidOperationException("Завершённый или отменённый период изменять нельзя.");
            return row;
        }
        internal static void Save(int roomId,RoomPeriodRow original,DateTime start,DateTime end,string reason)
        {
            Access(); start=start.Date;end=end.Date;StayRules.Nights(start,end);reason=StayRules.Reason(reason);
            using(var c=new hotelSystemEntities1())
            {
                RoomAvailability.EnsureSchema(c);
                var store=RoomAvailability.Store(c);store.Connection.Open();
                using(var tx=store.Connection.BeginTransaction(IsolationLevel.Serializable))
                {
                    RoomAvailability.LockRoom(c,roomId,tx);
                    var current=original==null?null:ReadCurrent(c,roomId,original);
                    if(current!=null && current.StartDate<DateTime.Today)
                    {
                        if(start!=current.StartDate || end<DateTime.Today)
                            throw new ArgumentException("Для начавшегося периода начало менять нельзя; окончание — не раньше сегодня.");
                    }
                    else if(start<DateTime.Today) throw new ArgumentException("Начало нового или будущего периода не может быть в прошлом.");
                    if(RoomAvailability.BookedIds(c,start,end,roomId).Any())
                        throw new InvalidOperationException("Период пересекается с действующим бронированием. Бронь не отменена: выберите другие даты.");
                    if(RoomAvailability.BlockedIds(c,start,end,roomId,current==null?0:current.Id).Any())
                        throw new InvalidOperationException("Период пересекается с другой действующей недоступностью этого номера.");
                    var args=new object[]{RoomAvailability.P("@room",SqlDbType.Int,roomId),
                        RoomAvailability.P("@start",SqlDbType.Date,start),RoomAvailability.P("@end",SqlDbType.Date,end),
                        RoomAvailability.P("@reason",SqlDbType.NVarChar,reason,500)};
                    if(current==null)
                        store.ExecuteStoreCommand(@"INSERT dbo.roomUnavailablePeriods(roomId,startDate,endDate,reason)
                            VALUES(@room,@start,@end,@reason)",args);
                    else
                    {
                        var list=args.ToList();list.Add(RoomAvailability.P("@id",SqlDbType.Int,current.Id));
                        list.Add(RoomAvailability.P("@version",SqlDbType.Binary,current.Version,8));
                        int changed=store.ExecuteStoreCommand(@"UPDATE dbo.roomUnavailablePeriods SET startDate=@start,endDate=@end,reason=@reason
                            WHERE roomId=@room AND periodId=@id AND rowVersion=@version",list.ToArray());
                        if(changed!=1) throw new InvalidOperationException("Период изменён другим экземпляром программы. Обновите список.");
                    }
                    tx.Commit();
                }
            }
        }
        internal static void CancelOrFinish(int roomId,RoomPeriodRow original)
        {
            Access();if(original==null) throw new ArgumentException("Выберите период.");
            using(var c=new hotelSystemEntities1())
            {
                RoomAvailability.EnsureSchema(c);var store=RoomAvailability.Store(c);store.Connection.Open();
                using(var tx=store.Connection.BeginTransaction(IsolationLevel.Serializable))
                {
                    RoomAvailability.LockRoom(c,roomId,tx);var row=ReadCurrent(c,roomId,original);
                    // Сохраняем прошедшую часть начавшегося ремонта, освобождая номер с сегодняшнего дня.
                    string sql=row.StartDate<DateTime.Today
                        ? "UPDATE dbo.roomUnavailablePeriods SET endDate=@today WHERE roomId=@room AND periodId=@id AND rowVersion=@version"
                        : "UPDATE dbo.roomUnavailablePeriods SET isCanceled=1 WHERE roomId=@room AND periodId=@id AND rowVersion=@version";
                    int changed=store.ExecuteStoreCommand(sql,RoomAvailability.P("@today",SqlDbType.Date,DateTime.Today),
                        RoomAvailability.P("@room",SqlDbType.Int,roomId),RoomAvailability.P("@id",SqlDbType.Int,row.Id),
                        RoomAvailability.P("@version",SqlDbType.Binary,row.Version,8));
                    if(changed!=1) throw new InvalidOperationException("Период уже изменён. Обновите список.");
                    tx.Commit();
                }
            }
        }
    }
}
