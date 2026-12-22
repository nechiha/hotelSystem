using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace курсовая
{
    public partial class mainPage : Page
    {
        private ICollectionView _roomsView;
        private bool _initializing=true;
        private DateTime _start,_end;
        private int _guests;
        public mainPage()
        {
            InitializeComponent();
            searchArrivalPicker.SelectedDate=DateTime.Today;
            searchDeparturePicker.SelectedDate=DateTime.Today.AddDays(1);
            for(int i=1;i<=4;i++) searchGuestsCB.Items.Add(i);
            searchGuestsCB.SelectedIndex=0;
            _initializing=false;
            RunSearch();
        }
        private void SearchDates_Changed(object sender,SelectionChangedEventArgs e)
        {
            if(_initializing || RoomsListBox==null)return;
            _roomsView=null;RoomsListBox.ItemsSource=null;
            searchSummary.Text="Параметры изменены. Нажмите «Найти номера», чтобы обновить доступность и цену.";
        }
        private void SearchRooms_Click(object sender,RoutedEventArgs e){RunSearch();}
        private void RunSearch()
        {
            _roomsView=null;RoomsListBox.ItemsSource=null;
            try
            {
                if(!searchArrivalPicker.SelectedDate.HasValue || !searchDeparturePicker.SelectedDate.HasValue || searchGuestsCB.SelectedItem==null)
                    throw new ArgumentException("Выберите даты заезда/выезда и количество гостей.");
                _start=searchArrivalPicker.SelectedDate.Value.Date;_end=searchDeparturePicker.SelectedDate.Value.Date;
                _guests=(int)searchGuestsCB.SelectedItem;
                var rooms=RoomAvailability.Search(_start,_end,_guests);
                _roomsView=CollectionViewSource.GetDefaultView(rooms);_roomsView.Filter=FilterRooms;
                RoomsListBox.ItemsSource=_roomsView;UpdateSummary();
            }
            catch(Exception ex)
            {
                searchSummary.Text="Поиск не выполнен: "+ex.Message;
                MessageBox.Show(ex.Message,"Поиск номеров",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }
        private void UpdateSummary()
        {
            if(_roomsView==null)return;
            int count=_roomsView.Cast<object>().Count();
            searchSummary.Text=string.Format("{0:dd.MM.yyyy} — {1:dd.MM.yyyy}; гостей: {2}. Найдено с учётом фильтров: {3}. Цена предварительная, без услуг.",_start,_end,_guests,count);
        }
        private bool FilterRooms(object item)
        {
            dynamic room = item;

            string searchText = mainSearchTB.Text?.Trim().ToLower() ?? "";
            string filterTag = (filtersCB.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";

            // 1. Поиск по тексту
            if (!string.IsNullOrEmpty(searchText))
            {
                bool matchesSearch = room.roomNumber.ToString().Contains(searchText) ||
                    (room.roomDescription?.ToLower().Contains(searchText) ?? false) ||
                    (room.typeName?.ToLower().Contains(searchText) ?? false);

                if (!matchesSearch) return false;
            }

            // 2. Фильтр по типу номера
            if (filterTag?.StartsWith("Type_") == true)
            {
                int typeId = Convert.ToInt32(filterTag.Replace("Type_", ""));
                if (room.typeId != typeId) return false;
            }

            // 3. Фильтр по этажу
            if (filterTag?.StartsWith("Floor_") == true)
            {
                int floor = Convert.ToInt32(filterTag.Replace("Floor_", ""));
                if (room.roomFloor != floor) return false;
            }

            // 4. Фильтр по цене
            if (filterTag?.StartsWith("Price_") == true)
            {
                if (!room.canBook) return false;
                var parts = filterTag.Replace("Price_", "").Split('_');
                double minPrice = double.Parse(parts[0]);
                double maxPrice = double.Parse(parts[1]);

                if (room.price < minPrice || room.price > maxPrice) return false;
            }

            return true;
        }


        private void RefreshFilters(){if(_roomsView!=null){_roomsView.Refresh();UpdateSummary();}}
        private void mainSearchTB_TextChanged(object sender,TextChangedEventArgs e){RefreshFilters();}
        private void filterComboBox_SelectionChanged(object sender,SelectionChangedEventArgs e){RefreshFilters();}
        private void resetFiltersBtn_Click(object sender,RoutedEventArgs e)
        { mainSearchTB.Text="";filtersCB.SelectedIndex=0;RefreshFilters(); }
        private void Card_MouseLeftButtonDown(object sender,MouseButtonEventArgs e)
        {
            var element=sender as FrameworkElement;
            var room=element==null?null:element.DataContext as AvailableRoomRow;
            if(room==null || _roomsView==null)return;
            try
            {
                var window=new roomReviewWindow(room,roomReviewWindow.InfoCardMode.RoomOverview,_start,_end,_guests);
                var owner=Window.GetWindow(this);if(owner!=null)window.Owner=owner;
                window.ShowDialog();
            }
            catch(Exception ex){MessageBox.Show(ex.Message,"Просмотр номера",MessageBoxButton.OK,MessageBoxImage.Warning);}
            RunSearch(); // Возврат из модального окна всегда обновляет доступность и цену.
        }
    }
}
