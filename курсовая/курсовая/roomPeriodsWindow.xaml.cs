using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace курсовая
{
    public partial class roomPeriodsWindow:Window
    {
        private readonly int _roomId;
        private RoomPeriodRow _selected;
        private bool _initialized;
        public roomPeriodsWindow(int roomId) { InitializeComponent();_roomId=roomId; }
        private void Window_Loaded(object sender,RoutedEventArgs e)
        {
            if(_initialized)return;_initialized=true;
            try
            {
                RoomEditService.EnsureAccess();
                using(var c=new hotelSystemEntities1())
                {
                    var room=c.rooms.SingleOrDefault(r=>r.roomId==_roomId);
                    if(room==null)throw new InvalidOperationException("Номер не найден.");
                    headingText.Text="Недоступность комнаты № "+room.roomNumber;
                }
                Reload();
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,"Недоступность номера",MessageBoxButton.OK,MessageBoxImage.Warning);Close();}
        }
        private void Reload()
        {
            periodsGrid.ItemsSource=RoomPeriodService.List(_roomId);
            ResetEditor();
        }
        private void ResetEditor()
        {
            periodsGrid.SelectedItem=null;_selected=null;
            startPicker.SelectedDate=DateTime.Today;endPicker.SelectedDate=DateTime.Today.AddDays(1);reasonTB.Text="";
            modeText.Text="Новый период";savePeriodBtn.IsEnabled=true;cancelPeriodBtn.IsEnabled=false;
        }
        private void Period_Selected(object sender,SelectionChangedEventArgs e)
        {
            if(startPicker==null)return;
            _selected=periodsGrid.SelectedItem as RoomPeriodRow;
            if(_selected==null)return;
            startPicker.SelectedDate=_selected.StartDate;endPicker.SelectedDate=_selected.EndDate;reasonTB.Text=_selected.Reason;
            bool editable=!_selected.IsCanceled && _selected.EndDate>DateTime.Today;
            modeText.Text=(editable?"Изменение периода № ":"Просмотр периода № ")+_selected.Id;
            savePeriodBtn.IsEnabled=editable;cancelPeriodBtn.IsEnabled=editable;
        }
        private void Save_Click(object sender,RoutedEventArgs e)
        {
            try
            {
                if(!startPicker.SelectedDate.HasValue||!endPicker.SelectedDate.HasValue)
                    throw new ArgumentException("Укажите обе даты.");
                RoomPeriodService.Save(_roomId,_selected,startPicker.SelectedDate.Value,endPicker.SelectedDate.Value,reasonTB.Text);
            }
            catch(Exception ex)
            {
                MessageBox.Show(this,"Сохранение не подтверждено.\n"+ex.Message+
                    "\nПри ошибке соединения нажмите «Обновить» и проверьте результат перед повтором.","Недоступность номера",MessageBoxButton.OK,MessageBoxImage.Warning);return;
            }
            RefreshAfterSave("Период сохранён.");
        }
        private void CancelPeriod_Click(object sender,RoutedEventArgs e)
        {
            if(_selected==null)return;
            string message=_selected.StartDate<DateTime.Today
                ? "Завершить недоступность с сегодняшнего дня? Прошедшая часть периода сохранится."
                : "Отменить выбранный период недоступности? Запись останется в списке как отменённая.";
            if(MessageBox.Show(this,message,"Подтверждение",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{RoomPeriodService.CancelOrFinish(_roomId,_selected);}
            catch(Exception ex){MessageBox.Show(this,ex.Message+"\nОбновите список перед повтором.","Операция не подтверждена",MessageBoxButton.OK,MessageBoxImage.Warning);return;}
            RefreshAfterSave("Недоступность отменена или завершена.");
        }
        private void RefreshAfterSave(string message)
        {
            try{Reload();MessageBox.Show(this,message,"Готово",MessageBoxButton.OK,MessageBoxImage.Information);}
            catch(Exception ex){savePeriodBtn.IsEnabled=false;cancelPeriodBtn.IsEnabled=false;
                MessageBox.Show(this,"Изменения сохранены, но список не обновлён. Закройте и откройте окно заново.\n"+ex.Message,"Обновление списка",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
        private void Refresh_Click(object sender,RoutedEventArgs e)
        {try{Reload();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Обновление списка",MessageBoxButton.OK,MessageBoxImage.Warning);}}
        private void New_Click(object sender,RoutedEventArgs e){ResetEditor();}
        private void Close_Click(object sender,RoutedEventArgs e){Close();}
    }
}
