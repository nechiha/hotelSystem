using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace курсовая
{
    public sealed class BookingHistoryRow
    {
        public int bookingId {get;set;}public int roomId {get;set;}public int roomNumber {get;set;}
        public string roomImage {get;set;}public string typeName {get;set;}
        public string guestName {get;set;}public string guestPhone {get;set;}public int guests {get;set;}
        public DateTime arrivingDate {get;set;}public DateTime departureDate {get;set;}
        public DateTime? actualArrival {get;set;}public DateTime? actualDeparture {get;set;}
        public int bookingStatusId {get;set;}public int state {get;set;}public bool isLegacy {get;set;}
        public bool singleRoom {get;set;}public string extraOptions {get;set;}public string billText {get;set;}
        public string recordKind {get{return isLegacy?"Старая запись — фактические отметки не велись":"Новая система проживания";}}
        public string displayStatus
        {
            get
            {
                if(isLegacy)
                {
                    if(bookingStatusId==2)return "Отменено · старая запись";
                    if(departureDate.Date<=DateTime.Today)return "Завершено по датам";
                    if(arrivingDate.Date>DateTime.Today)return "Предстоящее · старая запись";
                    return "Текущее по датам";
                }
                switch(state)
                {
                    case BookingLifeRules.Expected:return departureDate.Date<=DateTime.Today?"Не заселён · срок истёк":"Ожидается";
                    case BookingLifeRules.CheckedIn:return departureDate.Date<DateTime.Today?"Заселён · выезд просрочен":"Заселён";
                    case BookingLifeRules.CheckedOut:return "Выселен";
                    default:return "Отменён";
                }
            }
        }
        public Brush statusColor {get{return state==BookingLifeRules.Canceled?Brushes.Firebrick:
            ((!isLegacy && state==BookingLifeRules.CheckedIn)||(isLegacy && bookingStatusId==1 && arrivingDate.Date<=DateTime.Today && departureDate.Date>DateTime.Today))?Brushes.SeaGreen:
            ((!isLegacy && state==BookingLifeRules.CheckedOut)||(isLegacy && departureDate.Date<=DateTime.Today))?Brushes.Gray:Brushes.DarkOrange;}}
        public string actualArrivalText {get{return isLegacy?"Не фиксировалось":actualArrival.HasValue?actualArrival.Value.ToString("dd.MM.yyyy HH:mm:ss"):"Не заселён";}}
        public string actualDepartureText {get{return isLegacy?"Не фиксировалось":actualDeparture.HasValue?actualDeparture.Value.ToString("dd.MM.yyyy HH:mm:ss"):"Не отмечено";}}
        public string durationText
        {
            get
            {
                if(isLegacy)
                {
                    int days=bookingStatusId==2 || arrivingDate.Date>DateTime.Today?0:
                        ((departureDate.Date<=DateTime.Today?departureDate.Date:DateTime.Today)-arrivingDate.Date).Days;
                    return "Дней по прежнему расчёту: "+days;
                }
                if(!actualArrival.HasValue)return "Фактическое проживание ещё не началось";
                return "Ночей по фактическим датам: "+((actualDeparture??DateTime.Now).Date-actualArrival.Value.Date).Days;
            }
        }
        public bool canEdit {get{return singleRoom && BookingLifeRules.CanEdit(isLegacy,state,arrivingDate,DateTime.Today);}}
        public bool canCheckIn {get{return singleRoom && BookingLifeRules.CanCheckIn(isLegacy,state,arrivingDate,departureDate,DateTime.Today);}}
        public bool canCheckOut {get{return singleRoom && BookingLifeRules.CanCheckOut(isLegacy,state);}}
        public bool canCancel {get{return singleRoom && BookingLifeRules.CanCancel(isLegacy,state,arrivingDate,DateTime.Today);}}
    }
    internal static class BookingHistoryData
    {
        internal static List<BookingHistoryRow> Load()
        {
            using(var c=new hotelSystemEntities1())
            {
                RoomAvailability.EnsureSchema(c);
                var life=BookingLifecycleStore.List(c).ToDictionary(x=>x.BookingId);
                var bills=c.bills.ToList().GroupBy(x=>x.bookingId).ToDictionary(g=>g.Key,g=>g.ToList());
                var optionRows=c.bookingOptions.Select(o=>new{o.bookingId,o.options.optionName}).ToList();
                var optionNames=optionRows.GroupBy(o=>o.bookingId).ToDictionary(g=>g.Key,g=>string.Join(", ",g.Select(x=>x.optionName)));
                var data=c.bookingRooms.Select(br=>new{br.bookingId,br.roomId,br.arrivingDate,br.departureDate,
                    br.rooms.roomNumber,br.rooms.roomImage,br.rooms.roomTypes.typeName,
                    br.bookings.amountOfPeople,br.bookings.bookingStatusId,
                    br.bookings.clients.clientSurname,br.bookings.clients.clientName,br.bookings.clients.clientPatronomyc,br.bookings.clients.clientPhone}).ToList();
                var counts=data.GroupBy(x=>x.bookingId).ToDictionary(g=>g.Key,g=>g.Count());
                return data.Select(x=>
                {
                    BookingLifeRow l;life.TryGetValue(x.bookingId,out l);
                    List<bills> invoice;bills.TryGetValue(x.bookingId,out invoice);
                    string opts;optionNames.TryGetValue(x.bookingId,out opts);
                    return new BookingHistoryRow{bookingId=x.bookingId,roomId=x.roomId,roomNumber=x.roomNumber,roomImage=x.roomImage,typeName=x.typeName,
                        guestName=(x.clientSurname+" "+x.clientName+" "+x.clientPatronomyc).Trim(),guestPhone=x.clientPhone,guests=x.amountOfPeople,
                        arrivingDate=x.arrivingDate,departureDate=x.departureDate,bookingStatusId=x.bookingStatusId,
                        isLegacy=l==null,state=l==null?(x.bookingStatusId==1?BookingLifeRules.Expected:x.bookingStatusId==2?BookingLifeRules.Canceled:0):l.State,
                        actualArrival=l==null?null:l.ActualArrival,actualDeparture=l==null?null:l.ActualDeparture,
                        singleRoom=counts[x.bookingId]==1,extraOptions=string.IsNullOrEmpty(opts)?"—":opts,
                        billText=invoice==null?"Счёт не найден":invoice.Count==1?invoice[0].total.ToString("0.00")+" ₽":"Несколько счетов — требуется проверка"};
                }).OrderByDescending(x=>x.arrivingDate).ThenByDescending(x=>x.bookingId).ToList();
            }
        }
    }
}
