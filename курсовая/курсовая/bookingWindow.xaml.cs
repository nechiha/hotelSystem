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
using курсовая.Properties;

namespace курсовая
{
    public partial class bookingWindow : Window
    {
        public int SelectedRoomId { get; set; }
        public double RoomPrice { get; set; }
        public DateTime? InitialArrivalDate { get; set; }
        public DateTime? InitialDepartureDate { get; set; }
        public int InitialGuests { get; set; } = 1;
        private bool _ready, _saving, _uncertain;

        public class SelectedOption
        {
            public int optionId { get; set; }
            public string optionName { get; set; }
            public double price { get; set; }
        }

        private System.Collections.ObjectModel.ObservableCollection<SelectedOption> _selectedOptions
            = new System.Collections.ObjectModel.ObservableCollection<SelectedOption>();



        private void Phone_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(char.IsDigit);
        }

        private void Phone_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetDataPresent(typeof(string)))
            {
                string text = ((string)e.DataObject.GetData(typeof(string))).Replace(" ", "");
                if (!text.All(char.IsDigit)) e.CancelCommand();
            }
            else e.CancelCommand();
        }




        public bookingWindow()
        {
            InitializeComponent();
            LoadOptions();

            arriveDatePick.SelectedDateChanged += (s, e) => { UpdateTotalPrice(); ValidateInput(); };
            departureDatePick.SelectedDateChanged += (s, e) => { UpdateTotalPrice(); ValidateInput(); };

            this.Loaded += BookingWindow_Loaded;

            selectedOptionsList.ItemsSource = _selectedOptions;

        }

        private void LoadOptions()
        {
            using (var context = new hotelSystemEntities1())
            {
                var options = context.options
                    .Where(o => o.optionId != 1)
                    .ToList();
                insertOptionCB.ItemsSource = options;
                insertOptionCB.DisplayMemberPath = "optionName";
                insertOptionCB.SelectedValuePath = "optionId";
            }
        }

        private void addOptionBtn_Click(object sender, RoutedEventArgs e)
        {
            if (insertOptionCB.SelectedItem == null)
            {
                MessageBox.Show("Выберите услугу перед добавлением", "Внимание",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var selected = insertOptionCB.SelectedItem as options;

            if (_selectedOptions.Any(o => o.optionId == selected.optionId))
            {
                MessageBox.Show("Эта услуга уже добавлена", "Внимание",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            _selectedOptions.Add(new SelectedOption
            {
                optionId = selected.optionId,
                optionName = selected.optionName,
                price = selected.price
            });

            insertOptionCB.SelectedIndex = -1;
            UpdateTotalPrice();
        }

        private void removeOptionBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag != null)
            {
                int optionId = (int)fe.Tag;
                var toRemove = _selectedOptions.FirstOrDefault(o => o.optionId == optionId);
                if (toRemove != null)
                {
                    _selectedOptions.Remove(toRemove);
                    UpdateTotalPrice();
                }
            }
        }

        private void BookingWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                DateTime start=(InitialArrivalDate??DateTime.Today).Date;
                DateTime end=(InitialDepartureDate??start.AddDays(1)).Date;
                StayRules.ValidateNewStay(start,end,InitialGuests,DateTime.Today);
                int capacity;
                using(var context=new hotelSystemEntities1())
                {
                    RoomAvailability.EnsureSchema(context);
                    var room=context.rooms.SingleOrDefault(r=>r.roomId==SelectedRoomId);
                    if(room==null)throw new InvalidOperationException("Номер не найден. Обновите поиск.");
                    capacity=StayRules.Capacity(room.typeId);
                    if(InitialGuests>capacity)throw new InvalidOperationException("Вместимость изменилась. Обновите поиск.");
                    RoomAvailability.EnsureAvailable(context,SelectedRoomId,start,end);
                    double currentPrice=RoomAvailability.NightPrice(context,room.typeId);
                    if(currentPrice!=RoomPrice)
                        MessageBox.Show(this,"Тариф изменился после поиска. В форме будет показана актуальная стоимость.","Стоимость",MessageBoxButton.OK,MessageBoxImage.Information);
                    RoomPrice=currentPrice;
                }
                peopleAmountCB.Items.Clear();
                for(int i=1;i<=capacity;i++)peopleAmountCB.Items.Add(i);
                peopleAmountCB.SelectedItem=InitialGuests;
                arriveDatePick.SelectedDate=start;
                departureDatePick.SelectedDate=end;
                _ready=true;UpdateTotalPrice();ValidateInput();
            }
            catch(Exception ex)
            {
                MessageBox.Show(this,ex.Message,"Бронирование",MessageBoxButton.OK,MessageBoxImage.Warning);
                Close();
            }
        }

        private void ValidateInput(object sender = null, EventArgs e = null)
        {
            bool surnameOk = !string.IsNullOrWhiteSpace(insertSurname.Text);
            bool nameOk = !string.IsNullOrWhiteSpace(insertName.Text);
            bool phoneOk = insertPhone.Text.Trim().Length >= 5;
            bool datesOk = arriveDatePick.SelectedDate.HasValue &&
                           arriveDatePick.SelectedDate.Value.Date >= DateTime.Today &&
                           departureDatePick.SelectedDate.HasValue &&
                           (departureDatePick.SelectedDate.Value.Date
                                - arriveDatePick.SelectedDate.Value.Date).Days > 0;
            bool peopleOk = peopleAmountCB.SelectedItem != null;

            MarkField(insertSurname, surnameOk);
            MarkField(insertName, nameOk);
            MarkField(insertPhone, phoneOk);

            toBookBtn.IsEnabled = _ready && !_saving && !_uncertain && surnameOk && nameOk && phoneOk && datesOk && peopleOk;
        }

        private void MarkField(Control field, bool isOk)
        {
            field.BorderBrush = isOk
                ? new SolidColorBrush(Color.FromRgb(0xE4, 0x90, 0xA5)) // обычный розовый
                : new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35)); // красный при ошибке
            field.BorderThickness = new Thickness(1.5);
        }


        /// <summary>
        /// Обновляет отображение общей стоимости
        /// </summary>
        private void UpdateTotalPrice()
        {
            if (!arriveDatePick.SelectedDate.HasValue || !departureDatePick.SelectedDate.HasValue)
            {
                if (totalPriceText != null) totalPriceText.Text = "0.00 ₽";
                return;
            }

            int days = (departureDatePick.SelectedDate.Value.Date
                        - arriveDatePick.SelectedDate.Value.Date).Days;
            if (days <= 0)
            {
                if (totalPriceText != null) totalPriceText.Text = "0.00 ₽";
                return;
            }

            try
            {
                double total = StayRules.Total(RoomPrice, days, _selectedOptions.Sum(o => o.price));
                if (totalPriceText != null) totalPriceText.Text = $"{total:0.00} ₽";
            }
            catch (ArgumentException)
            {
                if (totalPriceText != null) totalPriceText.Text = "Проверьте стоимость";
            }
        }

        /// <summary>
        /// Кнопка "Забронировать" — сохраняет всё в БД
        /// </summary>
        private void toBookBtn_Click(object sender, RoutedEventArgs e)
        {
            if(!_ready || _saving || _uncertain)return;
            _saving=true;toBookBtn.IsEnabled=false;
            try
            {
                if(!arriveDatePick.SelectedDate.HasValue || !departureDatePick.SelectedDate.HasValue || peopleAmountCB.SelectedItem==null)
                    throw new ArgumentException("Выберите даты и количество гостей.");
                var request=new BookingRequest
                {
                    RoomId=SelectedRoomId,Guests=(int)peopleAmountCB.SelectedItem,
                    Start=arriveDatePick.SelectedDate.Value.Date,End=departureDatePick.SelectedDate.Value.Date,
                    Surname=insertSurname.Text,Name=insertName.Text,Patronymic=insertPatronomyc.Text,Phone=insertPhone.Text,
                    ExpectedNightPrice=RoomPrice,
                    Options=_selectedOptions.Select(o=>new BookingOptionQuote{Id=o.optionId,Price=o.price}).ToList()
                };
                var result=BookingCreateService.Create(request);
                MessageBox.Show(this,$"Бронирование № {result.Id} создано.\nСчёт: {result.Total:0.00} ₽",
                    "Готово",MessageBoxButton.OK,MessageBoxImage.Information);
                DialogResult=true;
            }
            catch(BookingCommitUncertainException ex)
            {
                _uncertain=true;
                MessageBox.Show(this,ex.Message,"Проверьте историю",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
            catch(Exception ex)
            {
                MessageBox.Show(this,"Бронирование не сохранено.\n"+ex.Message,"Бронирование",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
            finally{_saving=false;ValidateInput();}
        }

        private void escapeFromBookingBtn_Click(object sender, RoutedEventArgs e) => this.Close();

        /// <summary>
        /// Вспомогательный метод для поиска элемента по имени в визуальном дереве
        /// </summary>       

        private void arriveDatePick_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {

        }

        private void departureDatePick_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {

        }
    }
}
