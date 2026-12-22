using System;
using System.Collections.Generic;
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
using System.Windows.Shapes;

namespace курсовая
{
    public partial class roomReviewWindow : Window
    {
        private readonly dynamic _roomData;
        private readonly InfoCardMode _currentMode;
        private readonly DateTime? _searchStart,_searchEnd;
        private readonly int _searchGuests;

        public enum InfoCardMode
        {
            RoomOverview,
            BookingHistory
        }

        // 🔥 ОДИН конструктор на все случаи
        public roomReviewWindow(dynamic roomData, InfoCardMode mode = InfoCardMode.RoomOverview, DateTime? searchStart = null, DateTime? searchEnd = null, int searchGuests = 1)
        {
            InitializeComponent();

            _roomData = roomData;
            _currentMode = mode;
            _searchStart=searchStart;_searchEnd=searchEnd;_searchGuests=searchGuests;

            this.DataContext = _roomData;

            LoadRoomData();
            LoadUserControl();
        }

        private void LoadRoomData()
        {
            this.Title = _currentMode == InfoCardMode.RoomOverview
                ? $"Номер {_roomData.roomNumber}"      // 🔥 маленькая r
                : $"Бронирование: номер {_roomData.roomNumber}";

            roomNumberTB.Text = $"№ {_roomData.roomNumber}";  // 🔥 маленькая r
            roomTypeText.Text = _roomData.typeName?.ToString() ?? "Тип не указан";  // 🔥 маленькая t

            toBookBtn.Visibility = _currentMode == InfoCardMode.RoomOverview
                ? Visibility.Visible : Visibility.Hidden;
            var searchRow = _roomData as AvailableRoomRow;
            if (_currentMode == InfoCardMode.RoomOverview && searchRow != null && !searchRow.canBook)
            {
                toBookBtn.IsEnabled = false;
                toBookBtn.ToolTip = "Для этого типа номера не настроена цена активного тарифа.";
            }
        }


        private void LoadUserControl()
        {
            if (_currentMode == InfoCardMode.RoomOverview)
            {
                var roomCard = new RoomReviewCard();
                roomCard.SetRoomData(_roomData);
                DynamicContentControl.Content = roomCard;
            }
            else // BookingHistory
            {
                var historyCard = new BookingHistoryCard();
                historyCard.SetBookingData(_roomData);  // 🔥 Передаём тот же _roomData
                DynamicContentControl.Content = historyCard;
            }
        }

        private void escapeFromReviewBtn_Click(object sender, RoutedEventArgs e) => this.Close();
        private void toBookBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                int roomId = _roomData.roomId;
                var window = new bookingWindow
                {
                    Owner=this,SelectedRoomId=roomId,RoomPrice=(double)_roomData.price,
                    InitialArrivalDate=_searchStart,InitialDepartureDate=_searchEnd,InitialGuests=_searchGuests
                };
                if(window.ShowDialog()==true) DialogResult=true;
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,"Бронирование",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
    }
}
