using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MessageBox=HandyControl.Controls.MessageBox;

namespace курсовая
{
    public partial class BookingHistoryCard:UserControl
    {
        private int _bookingId;
        public BookingHistoryCard(){InitializeComponent();}
        public void SetBookingData(dynamic bookingData)
        {
            _bookingId=(int)bookingData.bookingId;
            // Повторное чтение: карточка списка могла устареть.
            var row=BookingHistoryData.Load().FirstOrDefault(r=>r.bookingId==_bookingId && r.roomId==(int)bookingData.roomId);
            if(row==null)throw new InvalidOperationException("Бронирование изменено или удалено. Обновите историю.");
            DataContext=row;
            editBookingBtn.Visibility=row.canEdit?Visibility.Visible:Visibility.Collapsed;
            checkInBtn.Visibility=row.canCheckIn?Visibility.Visible:Visibility.Collapsed;
            checkOutBtn.Visibility=row.canCheckOut?Visibility.Visible:Visibility.Collapsed;
            deleteBookingBtn.Visibility=row.canCancel?Visibility.Visible:Visibility.Collapsed;
        }
        private void Edit_Click(object sender,RoutedEventArgs e)
        {
            var owner=Window.GetWindow(this);
            try
            {
                var window=new editBookingWindow(_bookingId);if(owner!=null)window.Owner=owner;
                if(window.ShowDialog()==true && owner!=null)owner.Close();
            }
            catch(Exception ex){MessageBox.Show(ex.Message,"Редактирование брони",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
        private void Apply(BookingAction action)
        {
            var owner=Window.GetWindow(this);
            try
            {
                var snapshot=BookingLifecycleStore.Load(_bookingId);
                string question;
                if(action==BookingAction.CheckIn)
                    question="Подтвердить фактическое заселение сейчас?\nКомната № "+snapshot.RoomNumber+", "+snapshot.GuestName+".\nБудет записано текущее время компьютера.";
                else if(action==BookingAction.CheckOut)
                    question="Подтвердить фактический выезд сейчас?\nКомната № "+snapshot.RoomNumber+". Счёт автоматически не пересчитывается: доплаты и возвраты этим действием не оформляются.";
                else question="Отменить бронирование № "+snapshot.Id+"? Счёт останется в истории; возврат денег этим действием не оформляется.";
                if(MessageBox.Show(owner,question,"Подтверждение",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                BookingLifecycleService.Apply(snapshot,action);
                MessageBox.Show(owner,"Действие сохранено.","Готово",MessageBoxButton.OK,MessageBoxImage.Information);
                if(owner!=null)owner.Close();
            }
            catch(Exception ex)
            {
                MessageBox.Show(owner,ex.Message,"Действие не подтверждено",MessageBoxButton.OK,MessageBoxImage.Warning);
                // Возврат к истории обновляет кнопки после конфликта или неопределённого COMMIT.
                if(owner!=null)owner.Close();
            }
        }
        private void CheckIn_Click(object sender,RoutedEventArgs e){Apply(BookingAction.CheckIn);}
        private void CheckOut_Click(object sender,RoutedEventArgs e){Apply(BookingAction.CheckOut);}
        private void deleteBookingBtn_Click(object sender,RoutedEventArgs e){Apply(BookingAction.Cancel);}
    }
}
