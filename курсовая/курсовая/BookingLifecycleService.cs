using System;
using System.Data;
using System.Linq;

namespace курсовая
{
    internal enum BookingAction { CheckIn,CheckOut,Cancel }
    internal sealed class BookingOperationUncertainException:Exception
    {
        internal BookingOperationUncertainException(Exception inner)
            :base("Результат фиксации не подтверждён. Закройте окно и обновите историю перед повтором действия.",inner){}
    }
    internal static class BookingLifecycleService
    {
        internal static void Apply(BookingSnapshot expected,BookingAction action)
        {
            BookingLifecycleStore.EnsureStaff();
            if(expected==null)throw new ArgumentNullException("expected");
            bool commitAttempted=false;
            try
            {
                using(var c=new hotelSystemEntities1())
                {
                    RoomAvailability.EnsureSchema(c);var store=RoomAvailability.Store(c);store.Connection.Open();
                    using(var tx=store.Connection.BeginTransaction(IsolationLevel.Serializable))
                    {
                        RoomAvailability.LockRoom(c,expected.RoomId,tx);
                        var current=BookingLifecycleStore.Read(c,expected.Id);
                        if(!expected.Matches(current))throw new InvalidOperationException("Бронь изменилась после подтверждения. Откройте её заново.");
                        DateTime now=DateTime.Now;now=now.AddTicks(-(now.Ticks%TimeSpan.TicksPerSecond));
                        int next;
                        DateTime? arrival=current.Life==null?null:current.Life.ActualArrival;
                        DateTime? departure=current.Life==null?null:current.Life.ActualDeparture;
                        switch(action)
                        {
                            case BookingAction.CheckIn:
                                if(!BookingLifeRules.CanCheckIn(current.IsLegacy,current.State,current.Start,current.End,now))
                                    throw new InvalidOperationException("Заселить можно только новую ожидаемую бронь в период от даты заезда до дня перед выездом.");
                                if(BookingLifecycleStore.CheckedInRooms(c).Contains(current.RoomId))
                                    throw new InvalidOperationException("В этой комнате ещё числится другой заселённый гость. Сначала оформите его фактический выезд.");
                                var room=c.rooms.Single(r=>r.roomId==current.RoomId);
                                if(current.Guests>StayRules.Capacity(room.typeId))throw new InvalidOperationException("Количество гостей превышает вместимость комнаты.");
                                RoomAvailability.EnsureAvailable(c,current.RoomId,now.Date,current.End.Date,current.Id);
                                next=BookingLifeRules.CheckedIn;arrival=now;break;
                            case BookingAction.CheckOut:
                                if(!BookingLifeRules.CanCheckOut(current.IsLegacy,current.State))
                                    throw new InvalidOperationException("Выселить можно только гостя, отмеченного как заселённый в новой системе.");
                                if(!arrival.HasValue || now<arrival.Value)throw new InvalidOperationException("Проверьте системное время: выезд не может быть раньше фактического заезда.");
                                next=BookingLifeRules.CheckedOut;departure=now;break;
                            case BookingAction.Cancel:
                                if(!BookingLifeRules.CanCancel(current.IsLegacy,current.State,current.Start,now))
                                    throw new InvalidOperationException("Эту бронь нельзя отменить: гость уже заселён/выселен либо для старой записи дата заезда наступила.");
                                next=BookingLifeRules.Canceled;
                                c.bookings.Single(b=>b.bookingId==current.Id).bookingStatusId=2;
                                c.SaveChanges();break;
                            default:throw new ArgumentException("Неизвестное действие.");
                        }
                        // Старые записи не получают искусственно созданные фактические события.
                        if(!current.IsLegacy)
                        {
                            int changed=store.ExecuteStoreCommand(@"UPDATE dbo.bookingLifecycle
                                SET stateId=@state,actualArrival=@arrival,actualDeparture=@departure,updatedAt=SYSDATETIME()
                                WHERE bookingId=@id AND rowVersion=@version",
                                RoomAvailability.P("@state",SqlDbType.Int,next),RoomAvailability.P("@arrival",SqlDbType.DateTime2,arrival),
                                RoomAvailability.P("@departure",SqlDbType.DateTime2,departure),RoomAvailability.P("@id",SqlDbType.Int,current.Id),
                                RoomAvailability.P("@version",SqlDbType.Binary,current.Life.Version,8));
                            if(changed!=1)throw new InvalidOperationException("Состояние брони уже изменилось. Обновите историю.");
                        }
                        commitAttempted=true;tx.Commit();
                    }
                }
            }
            catch(Exception ex){if(commitAttempted)throw new BookingOperationUncertainException(ex);throw;}
        }
    }
}
