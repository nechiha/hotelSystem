using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MessageBox=HandyControl.Controls.MessageBox;

namespace курсовая
{
    public partial class editBookingWindow:Window
    {
        private readonly int _id;
        private BookingSnapshot _original;
        private List<BookingEditOption> _options;
        private BookingEditQuote _quote;
        private bool _initializing=true,_loaded,_saved,_saving,_uncertain,_roomsFresh;
        private int _preferredRoom;
        public editBookingWindow(int id){InitializeComponent();_id=id;}
        private void Window_Loaded(object sender,RoutedEventArgs e)
        {
            if(_loaded)return;
            try
            {
                _original=BookingEditService.Load(_id);_preferredRoom=_original.RoomId;
                headingText.Text="Изменение бронирования № "+_id;
                guestText.Text=_original.GuestName+" · "+_original.GuestPhone;
                oldTotalText.Text="Существующий счёт: "+_original.Total.ToString("0.00")+" ₽";
                startPicker.SelectedDate=_original.Start.Date;endPicker.SelectedDate=_original.End.Date;
                for(int i=1;i<=4;i++)guestsCB.Items.Add(i);guestsCB.SelectedItem=_original.Guests;
                _options=BookingEditService.Options(_original);optionsList.ItemsSource=_options;
                _initializing=false;FindRooms();_loaded=true;
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,"Изменение брони",MessageBoxButton.OK,MessageBoxImage.Warning);Close();}
        }
        private void InvalidateQuote()
        {_quote=null;if(saveBtn!=null)saveBtn.IsEnabled=false;if(quoteText!=null)quoteText.Text="Изменения не рассчитаны";}
        private void SearchInputs_Changed(object sender,SelectionChangedEventArgs e)
        {
            if(_initializing)return;_roomsFresh=false;InvalidateQuote();roomCB.ItemsSource=null;roomCB.IsEnabled=false;
            roomsHint.Text="Даты или гости изменены. Обновите доступные номера.";
        }
        private void Room_Changed(object sender,SelectionChangedEventArgs e)
        {
            if(_initializing)return;
            if(roomCB.SelectedValue is int)_preferredRoom=(int)roomCB.SelectedValue;
            InvalidateQuote();
        }
        private void Option_Click(object sender,RoutedEventArgs e){if(!_initializing)InvalidateQuote();}
        private void FindRooms()
        {
            InvalidateQuote();_roomsFresh=false;roomCB.ItemsSource=null;
            if(!startPicker.SelectedDate.HasValue||!endPicker.SelectedDate.HasValue||guestsCB.SelectedItem==null)
                throw new ArgumentException("Укажите обе даты и количество гостей.");
            var rooms=BookingEditService.FindRooms(_original,startPicker.SelectedDate.Value,endPicker.SelectedDate.Value,(int)guestsCB.SelectedItem);
            roomCB.ItemsSource=rooms;roomCB.IsEnabled=true;roomCB.SelectedValue=_preferredRoom;
            _roomsFresh=true;roomsHint.Text="Доступно номеров: "+rooms.Count+". Выберите комнату; доступность будет проверена повторно при сохранении.";
        }
        private void FindRooms_Click(object sender,RoutedEventArgs e)
        {try{FindRooms();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Поиск номеров",MessageBoxButton.OK,MessageBoxImage.Warning);}}
        private BookingEditRequest Request()
        {
            if(_uncertain)throw new InvalidOperationException("Сначала закройте окно и проверьте историю: результат предыдущего сохранения неизвестен.");
            if(!_roomsFresh || !(roomCB.SelectedValue is int))throw new ArgumentException("Обновите список и выберите доступный номер.");
            if(!startPicker.SelectedDate.HasValue||!endPicker.SelectedDate.HasValue||guestsCB.SelectedItem==null)
                throw new ArgumentException("Укажите даты и количество гостей.");
            return new BookingEditRequest{RoomId=(int)roomCB.SelectedValue,Guests=(int)guestsCB.SelectedItem,
                Start=startPicker.SelectedDate.Value.Date,End=endPicker.SelectedDate.Value.Date,
                OptionIds=_options.Where(o=>o.IsSelected).Select(o=>o.Id).OrderBy(x=>x).ToArray()};
        }
        private void Calculate_Click(object sender,RoutedEventArgs e)
        {
            InvalidateQuote();
            try
            {
                _quote=BookingEditService.Quote(_original,Request());
                quoteText.Text="После изменения: "+_quote.Total.ToString("0.00")+" ₽. "+
                    (_quote.Repriced?"Пересчёт по текущим ценам.":"Меняется только число гостей: прежняя сумма сохранена.");
                saveBtn.IsEnabled=true;
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,"Расчёт",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
        private void Save_Click(object sender,RoutedEventArgs e)
        {
            if(_saving||_saved||_quote==null||_uncertain)return;
            _saving=true;saveBtn.IsEnabled=false;
            try
            {
                var request=Request();
                if(MessageBox.Show(this,"Сохранить изменения?\nПрежний счёт: "+_quote.OldTotal.ToString("0.00")+" ₽\nНовый счёт: "+_quote.Total.ToString("0.00")+" ₽",
                    "Подтверждение стоимости",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                BookingEditService.Save(_original,request,_quote);_saved=true;
                MessageBox.Show(this,"Бронирование и счёт обновлены.","Готово",MessageBoxButton.OK,MessageBoxImage.Information);DialogResult=true;
            }
            catch(BookingOperationUncertainException ex){_uncertain=true;InvalidateQuote();MessageBox.Show(this,ex.Message,"Проверьте историю",MessageBoxButton.OK,MessageBoxImage.Warning);}
            catch(Exception ex){InvalidateQuote();MessageBox.Show(this,ex.Message,"Изменения не сохранены",MessageBoxButton.OK,MessageBoxImage.Warning);}
            finally{_saving=false;saveBtn.IsEnabled=!_uncertain && !_saved && _quote!=null;}
        }
        private bool HasChanges()
        {
            if(!_loaded || _original==null)return false;
            return startPicker.SelectedDate!=_original.Start.Date || endPicker.SelectedDate!=_original.End.Date
                || !Equals(guestsCB.SelectedItem,_original.Guests) || !(roomCB.SelectedValue is int)
                || (int)roomCB.SelectedValue!=_original.RoomId
                || !new HashSet<int>(_original.OptionIds).SetEquals(_options.Where(o=>o.IsSelected).Select(o=>o.Id));
        }
        private void Window_Closing(object sender,CancelEventArgs e)
        {
            if(!_saved && !_uncertain && HasChanges())
                e.Cancel=MessageBox.Show(this,"Закрыть окно без сохранения изменений?","Отмена",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes;
        }
        private void Cancel_Click(object sender,RoutedEventArgs e){Close();}
    }
}
