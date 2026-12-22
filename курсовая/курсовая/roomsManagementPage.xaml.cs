using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace курсовая
{
    /// <summary>
    /// Логика взаимодействия для roomsManagementPage.xaml
    /// </summary>
    public partial class roomsManagementPage : Page
    {
        private ICollectionView _roomsView;

        public roomsManagementPage()
        {
            InitializeComponent();
            LoadFilters();
            LoadRooms();
        }

        private void LoadFilters()
        {
            managmentFilterCB.Items.Clear();
            managmentFilterCB.Items.Add("Все номера");
            managmentFilterCB.Items.Add("Только обычные");
            managmentFilterCB.Items.Add("Только VIP");
            managmentFilterCB.Items.Add("Свободны сегодня");
            managmentFilterCB.Items.Add("Заняты сегодня");
            managmentFilterCB.Items.Add("Недоступны сегодня");
            managmentFilterCB.SelectedIndex = 0;
            managmentFilterCB.SelectionChanged += (s, e) => _roomsView?.Refresh();
        }

        private void LoadRooms()
        {
            try { LoadRoomsCore(); }
            catch (Exception ex)
            {
                _roomsView=null;workloadDataGrid.ItemsSource=null;
                MessageBox.Show(ex.Message,"Номерной фонд",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }
        private void LoadRoomsCore()
        {
            using (var context = new hotelSystemEntities1())
            {
                DateTime today = DateTime.Today;
                DateTime todayEnd = today.AddDays(1);

                var occupiedTodayIds = RoomAvailability.BookedIds(context,today,todayEnd);
                var blockedTodayIds = RoomAvailability.BlockedIds(context,today,todayEnd);
                var checkedInIds = BookingLifecycleStore.CheckedInRooms(context);

                var rooms = (from r in context.rooms
                             join rt in context.roomTypes on r.typeId equals rt.typeId
                             select new
                             {
                                 r.roomId,
                                 r.roomNumber,
                                 r.roomFloor,
                                 r.typeId
                             })
                             .OrderBy(r => r.roomNumber)
                             .ToList()
                             .Select(r => new
                             {
                                 r.roomId,
                                 r.roomNumber,
                                 r.roomFloor,
                                 capacity = r.typeId > 4 ? r.typeId - 4 : r.typeId,
                                 category = r.typeId > 4 ? "VIP" : "Обычный",
                                 isBusyToday = occupiedTodayIds.Contains(r.roomId),
                                 isBlockedToday = blockedTodayIds.Contains(r.roomId),
                                 todayState = occupiedTodayIds.Contains(r.roomId)
                                     ? (blockedTodayIds.Contains(r.roomId) ? "Конфликт данных" : (checkedInIds.Contains(r.roomId) ? "Проживает" : "Забронирован"))
                                     : (blockedTodayIds.Contains(r.roomId) ? "Недоступен" : "Свободен")
                             })
                             .ToList();

                _roomsView = CollectionViewSource.GetDefaultView(rooms);
                _roomsView.Filter = FilterRooms;
                workloadDataGrid.ItemsSource = _roomsView;
            }
        }

        private bool FilterRooms(object item)
        {
            dynamic room = item;

            string search = searchManagementRoomsTB.Text?.Trim().ToLower() ?? "";
            if (!string.IsNullOrEmpty(search))
            {
                if (!room.roomNumber.ToString().Contains(search))
                    return false;
            }

            string filter = managmentFilterCB.SelectedItem?.ToString() ?? "Все номера";
            switch (filter)
            {
                case "Только обычные": return room.category == "Обычный";
                case "Только VIP": return room.category == "VIP";
                case "Свободны сегодня": return room.isBusyToday == false && room.isBlockedToday == false;
                case "Заняты сегодня": return room.isBusyToday == true;
                case "Недоступны сегодня": return room.isBlockedToday == true;
                default: return true;
            }
        }

        private void searchManagementRoomsTB_TextChanged(object sender, TextChangedEventArgs e)
        {
            _roomsView?.Refresh();
        }

        private void editRoomBtn_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button == null || !(button.Tag is int)) return;
            try
            {
                RoomEditService.EnsureAccess();
                var window = new editRoomWindow((int)button.Tag);
                var owner = Window.GetWindow(this);
                if (owner != null) window.Owner = owner;
                if (window.ShowDialog() != true) return;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось открыть редактирование.\n" + ex.Message,
                    "Редактирование номера", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Ошибка обновления списка не должна выглядеть как ошибка уже выполненного сохранения.
            try
            {
                var sort = _roomsView == null ? null : _roomsView.SortDescriptions.ToList();
                LoadRoomsCore(); // значения поиска и фильтра остаются прежними
                if (sort != null)
                    foreach (var item in sort) _roomsView.SortDescriptions.Add(item);
                MessageBox.Show("Изменения номера сохранены.", "Редактирование номера",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Изменения сохранены, но список не удалось обновить. Откройте раздел заново.\n"
                    + ex.Message, "Обновление списка", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void roomPeriodsBtn_Click(object sender,RoutedEventArgs e)
        {
            var button=sender as Button;
            if(button==null || !(button.Tag is int))return;
            try
            {
                RoomEditService.EnsureAccess();
                var window=new roomPeriodsWindow((int)button.Tag);
                var owner=Window.GetWindow(this);if(owner!=null)window.Owner=owner;
                window.ShowDialog();
            }
            catch(Exception ex){MessageBox.Show(ex.Message,"Недоступность номера",MessageBoxButton.OK,MessageBoxImage.Warning);}
            LoadRooms();
        }

        private void addRoomBtn_Click(object sender, RoutedEventArgs e)
        {
            var window = new addRoomWindow();
            window.ShowDialog();
            LoadRooms(); // обновляем список после добавления
        }
    }
}
