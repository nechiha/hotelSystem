using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace курсовая
{
    public sealed class BookingRoomChoice
    {public int Id {get;set;}public string Label {get;set;}}
    public sealed class BookingEditOption
    {public int Id {get;set;}public string Label {get;set;}public bool IsSelected {get;set;}}
    internal sealed class BookingEditRequest
    {
        internal int RoomId,Guests;internal DateTime Start,End;internal int[] OptionIds;
    }
    internal sealed class BookingEditQuote
    {
        internal int RoomId,Guests;internal DateTime Start,End;
        internal double OldTotal,Total,NightPrice;internal bool Repriced;
        internal Dictionary<int,double> OptionPrices;
        internal bool Matches(BookingEditQuote other)
        {
            return RoomId==other.RoomId && Guests==other.Guests && Start==other.Start && End==other.End
                && OldTotal==other.OldTotal && Total==other.Total && NightPrice==other.NightPrice
                && Repriced==other.Repriced && BookingLifeRules.SamePrices(OptionPrices,other.OptionPrices);
        }
    }
    internal static class BookingEditService
    {
        internal static BookingSnapshot Load(int id)
        {
            var value=BookingLifecycleStore.Load(id);ValidateEditable(value);return value;
        }
        private static void ValidateEditable(BookingSnapshot value)
        {
            if(!BookingLifeRules.CanEdit(value.IsLegacy,value.State,value.Start,DateTime.Today))
                throw new InvalidOperationException("Изменять можно только новую ожидаемую бронь с заездом позже сегодняшней даты. Старые записи остаются в прежней системе.");
            if(value.BillCount!=1)throw new InvalidOperationException("Для редактирования требуется один счёт бронирования.");
        }
        internal static List<BookingEditOption> Options(BookingSnapshot original)
        {
            using(var c=new hotelSystemEntities1())
                return c.options.Where(o=>o.optionId!=1).ToList().Select(o=>new BookingEditOption
                {
                    Id=o.optionId,IsSelected=original.OptionIds.Contains(o.optionId),
                    Label=o.optionName+" — сейчас "+o.price.ToString("0.00")+" ₽"
                        +(original.OptionPrices.ContainsKey(o.optionId)?"; в брони "+original.OptionPrices[o.optionId].ToString("0.00")+" ₽":"")
                }).ToList();
        }
        internal static List<BookingRoomChoice> FindRooms(BookingSnapshot original,DateTime start,DateTime end,int guests)
        {
            BookingLifecycleStore.EnsureStaff();ValidateEditable(original);
            StayRules.ValidateNewStay(start,end,guests,DateTime.Today);
            if(start.Date<=DateTime.Today)throw new ArgumentException("При редактировании новая дата заезда должна быть позже сегодняшней.");
            using(var c=new hotelSystemEntities1())
            {
                RoomAvailability.EnsureSchema(c);
                var busy=new HashSet<int>(RoomAvailability.BookedIds(c,start,end,0,original.Id));
                busy.UnionWith(RoomAvailability.BlockedIds(c,start,end));
                return c.rooms.OrderBy(r=>r.roomNumber).ToList()
                    .Where(r=>!busy.Contains(r.roomId) && StayRules.Capacity(r.typeId)>=guests)
                    .Select(r=>new BookingRoomChoice{Id=r.roomId,Label="№ "+r.roomNumber+" — "+StayRules.Capacity(r.typeId)+" мест, "+(r.typeId>4?"VIP":"обычный")}).ToList();
            }
        }
        private static BookingEditQuote Calculate(hotelSystemEntities1 c,BookingSnapshot current,BookingEditRequest request)
        {
            ValidateEditable(current);
            StayRules.ValidateNewStay(request.Start,request.End,request.Guests,DateTime.Today);
            if(request.Start.Date<=DateTime.Today)throw new ArgumentException("Новая дата заезда должна быть позже сегодняшней.");
            var ids=request.OptionIds??new int[0];
            if(ids.Length!=ids.Distinct().Count() || ids.Contains(1))throw new ArgumentException("Некорректный список услуг.");
            var room=c.rooms.SingleOrDefault(r=>r.roomId==request.RoomId);
            if(room==null || StayRules.Capacity(room.typeId)<request.Guests)throw new InvalidOperationException("Номер не найден или не вмещает выбранное количество гостей.");
            RoomAvailability.EnsureAvailable(c,request.RoomId,request.Start,request.End,current.Id);
            bool reprice=BookingLifeRules.Reprice(current.RoomId,request.RoomId,current.Start,request.Start,current.End,request.End,current.OptionIds,ids);
            if(!reprice && current.Guests==request.Guests)throw new ArgumentException("Нет изменений для сохранения.");
            var prices=new Dictionary<int,double>();
            double nightPrice=current.Life.NightPrice;
            if(reprice)
            {
                nightPrice=RoomAvailability.NightPrice(c,room.typeId);
                var options=c.options.Where(o=>ids.Contains(o.optionId)).ToList();
                if(options.Count!=ids.Length)throw new InvalidOperationException("Одна из выбранных услуг больше не существует. Обновите форму.");
                foreach(var o in options){StayRules.ValidatePrice(o.price);prices.Add(o.optionId,o.price);}
            }
            else prices=new Dictionary<int,double>(current.OptionPrices);
            double total=reprice?StayRules.Total(nightPrice,StayRules.Nights(request.Start,request.End),prices.OrderBy(x=>x.Key).Sum(x=>x.Value)):current.Total;
            return new BookingEditQuote{RoomId=request.RoomId,Guests=request.Guests,Start=request.Start.Date,End=request.End.Date,
                OldTotal=current.Total,Total=total,NightPrice=nightPrice,OptionPrices=prices,Repriced=reprice};
        }
        internal static BookingEditQuote Quote(BookingSnapshot original,BookingEditRequest request)
        {
            BookingLifecycleStore.EnsureStaff();
            using(var c=new hotelSystemEntities1())
            {
                RoomAvailability.EnsureSchema(c);
                var current=BookingLifecycleStore.Read(c,original.Id);
                if(!original.Matches(current))throw new InvalidOperationException("Бронь уже изменена. Закройте и откройте форму заново.");
                return Calculate(c,current,request);
            }
        }
        internal static void Save(BookingSnapshot original,BookingEditRequest request,BookingEditQuote confirmed)
        {
            BookingLifecycleStore.EnsureStaff();
            if(confirmed==null)throw new ArgumentException("Сначала рассчитайте изменения.");
            bool commitAttempted=false;
            try
            {
                using(var c=new hotelSystemEntities1())
                {
                    RoomAvailability.EnsureSchema(c);var store=RoomAvailability.Store(c);store.Connection.Open();
                    using(var tx=store.Connection.BeginTransaction(IsolationLevel.Serializable))
                    {
                        // При переносе между комнатами единый порядок исключает взаимную инверсию блокировок.
                        foreach(int id in new[]{original.RoomId,request.RoomId}.Distinct().OrderBy(x=>x))RoomAvailability.LockRoom(c,id,tx);
                        var current=BookingLifecycleStore.Read(c,original.Id);
                        if(!original.Matches(current))throw new InvalidOperationException("Бронь уже изменена. Откройте её заново.");
                        var fresh=Calculate(c,current,request);
                        if(!confirmed.Matches(fresh))throw new InvalidOperationException("Параметры или стоимость изменились после расчёта. Пересчитайте и подтвердите сумму заново.");
                        var b=c.bookings.Single(x=>x.bookingId==current.Id);b.amountOfPeople=fresh.Guests;
                        var br=c.bookingRooms.Single(x=>x.bookingRoomId==current.BookingRoomId);
                        br.roomId=fresh.RoomId;br.arrivingDate=fresh.Start;br.departureDate=fresh.End;
                        c.bills.Single(x=>x.billId==current.BillId).total=fresh.Total;
                        // Сохраняем неизменённые связи; не удаляем и не добавляем ту же услугу заново.
                        foreach(var opt in c.bookingOptions.Where(x=>x.bookingId==current.Id).ToList())
                            if(!fresh.OptionPrices.ContainsKey(opt.optionId))c.bookingOptions.Remove(opt);
                        foreach(int id in fresh.OptionPrices.Keys)
                            if(!current.OptionIds.Contains(id))c.bookingOptions.Add(new bookingOptions{bookingId=current.Id,optionId=id});
                        c.SaveChanges();
                        int changed=store.ExecuteStoreCommand(@"UPDATE dbo.bookingLifecycle
                            SET nightPrice=@price,optionsTotal=@options,nightCount=@nights,updatedAt=SYSDATETIME()
                            WHERE bookingId=@id AND rowVersion=@version AND stateId=1",
                            RoomAvailability.P("@price",SqlDbType.Float,fresh.NightPrice),RoomAvailability.P("@options",SqlDbType.Float,fresh.OptionPrices.OrderBy(x=>x.Key).Sum(x=>x.Value)),
                            RoomAvailability.P("@nights",SqlDbType.Int,StayRules.Nights(fresh.Start,fresh.End)),RoomAvailability.P("@id",SqlDbType.Int,current.Id),
                            RoomAvailability.P("@version",SqlDbType.Binary,current.Life.Version,8));
                        if(changed!=1)throw new InvalidOperationException("Состояние брони изменено. Обновите историю.");
                        BookingLifecycleStore.WriteOptions(c,current.Id,fresh.OptionPrices);
                        commitAttempted=true;tx.Commit();
                    }
                }
            }
            catch(Exception ex){if(commitAttempted)throw new BookingOperationUncertainException(ex);throw;}
        }
    }
}
