using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace курсовая
{
    internal sealed class BookingRequest
    {
        internal int RoomId,Guests; internal DateTime Start,End;
        internal string Surname,Name,Patronymic,Phone; internal double ExpectedNightPrice;
        internal List<BookingOptionQuote> Options=new List<BookingOptionQuote>();
    }
    internal sealed class BookingOptionQuote { internal int Id; internal double Price; }
    internal sealed class CreatedBooking { internal int Id; internal double Total; }
    internal sealed class BookingCommitUncertainException:Exception
    {
        internal BookingCommitUncertainException(int id,Exception inner)
            :base("Результат сохранения не подтверждён. Проверьте историю бронирований (возможный номер брони: "+id+"). Не создавайте бронь повторно, пока не проверите результат.",inner){}
    }
    internal static class BookingCreateService
    {
        private static string Field(string text,string name,int max,bool required)
        {
            text=(text??"").Trim();
            if((required && text.Length==0)||text.Length>max)
                throw new ArgumentException(name+": заполните поле корректно (не более "+max+" символов).");
            return text.Length==0?null:text;
        }
        internal static CreatedBooking Create(BookingRequest request)
        {
            BookingLifecycleStore.EnsureStaff();
            if(request==null) throw new ArgumentNullException("request");
            StayRules.ValidateNewStay(request.Start,request.End,request.Guests,DateTime.Today);
            string surname=Field(request.Surname,"Фамилия",100,true),name=Field(request.Name,"Имя",100,true);
            string patronymic=Field(request.Patronymic,"Отчество",100,false),phone=Field(request.Phone,"Телефон",20,true);
            if(phone.Length<5) throw new ArgumentException("Телефон должен содержать от 5 до 20 символов.");
            var selected=request.Options??new List<BookingOptionQuote>();
            if(selected.Any(o=>o==null)||selected.Select(o=>o.Id).Distinct().Count()!=selected.Count)
                throw new ArgumentException("Список услуг содержит ошибку или повтор.");
            bool commitAttempted=false;int bookingId=0;
            try
            {
                using(var c=new hotelSystemEntities1())
                {
                    RoomAvailability.EnsureSchema(c);var store=RoomAvailability.Store(c);store.Connection.Open();
                    using(var tx=store.Connection.BeginTransaction(IsolationLevel.Serializable))
                    {
                        RoomAvailability.LockRoom(c,request.RoomId,tx);
                        var room=c.rooms.Single(r=>r.roomId==request.RoomId);
                        if(request.Guests>StayRules.Capacity(room.typeId))
                            throw new ArgumentException("Количество гостей превышает текущую вместимость номера.");
                        RoomAvailability.EnsureAvailable(c,request.RoomId,request.Start,request.End);
                        double price=RoomAvailability.NightPrice(c,room.typeId);
                        if(price!=request.ExpectedNightPrice)
                            throw new InvalidOperationException("Цена проживания изменилась. Закройте форму, обновите поиск и проверьте новую стоимость.");
                        double optionsTotal=0;
                        foreach(var opt in selected)
                        {
                            var row=c.options.SingleOrDefault(o=>o.optionId==opt.Id);
                            if(row==null || row.optionId==1 || row.price!=opt.Price)
                                throw new InvalidOperationException("Состав или цена услуг изменились. Откройте форму бронирования заново.");
                            StayRules.ValidatePrice(row.price);optionsTotal+=row.price;
                        }
                        double total=StayRules.Total(price,StayRules.Nights(request.Start,request.End),optionsTotal);
                        var client=c.clients.FirstOrDefault(x=>x.clientSurname==surname && x.clientName==name
                            && x.clientPatronomyc==patronymic && x.clientPhone==phone);
                        if(client==null)
                        {
                            client=new clients{clientSurname=surname,clientName=name,clientPatronomyc=patronymic,clientPhone=phone};
                            c.clients.Add(client);c.SaveChanges();
                        }
                        var booking=new bookings{clientId=client.clientId,amountOfPeople=request.Guests,bookingStatusId=1};
                        c.bookings.Add(booking);c.SaveChanges();bookingId=booking.bookingId;
                        c.bookingRooms.Add(new bookingRooms{bookingId=bookingId,roomId=request.RoomId,
                            arrivingDate=request.Start.Date,departureDate=request.End.Date});
                        foreach(var opt in selected)c.bookingOptions.Add(new bookingOptions{bookingId=bookingId,optionId=opt.Id});
                        c.bills.Add(new bills{bookingId=bookingId,total=total});c.SaveChanges();
                        BookingLifecycleStore.InsertCreated(c,bookingId,price,StayRules.Nights(request.Start,request.End),
                            selected.ToDictionary(o=>o.Id,o=>o.Price));
                        commitAttempted=true;tx.Commit();
                        return new CreatedBooking{Id=bookingId,Total=total};
                    }
                }
            }
            catch(Exception ex)
            {
                if(commitAttempted) throw new BookingCommitUncertainException(bookingId,ex);
                throw;
            }
        }
    }
}
