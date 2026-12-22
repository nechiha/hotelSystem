using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace курсовая
{
    public partial class bookingHistoryPage:Page
    {
        private ICollectionView _bookingsView;
        public bookingHistoryPage(){InitializeComponent();LoadBookingHistory();}
        private void LoadBookingHistory()
        {
            try
            {
                var rows=BookingHistoryData.Load();_bookingsView=CollectionViewSource.GetDefaultView(rows);
                _bookingsView.Filter=FilterBookings;RoomsListBox.ItemsSource=_bookingsView;
            }
            catch(Exception ex){_bookingsView=null;RoomsListBox.ItemsSource=null;MessageBox.Show(ex.Message,"История",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
        private bool FilterBookings(object item)
        {
            var b=item as BookingHistoryRow;if(b==null)return false;var today=DateTime.Today;
            string text=(searchBookingTB.Text??"").Trim();
            if(text.Length>0 && !b.roomNumber.ToString().Contains(text) && b.guestName.IndexOf(text,StringComparison.CurrentCultureIgnoreCase)<0)return false;
            var selected=filtersCB.SelectedItem as ComboBoxItem;string tag=selected==null?"All":selected.Tag as string;
            switch(tag)
            {
                case "Upcoming":return b.state==BookingLifeRules.Expected && b.arrivingDate.Date>today;
                case "Current":return b.isLegacy?b.bookingStatusId==1 && b.arrivingDate.Date<=today && b.departureDate.Date>today:b.state==BookingLifeRules.CheckedIn;
                case "Completed":return b.isLegacy?b.bookingStatusId==1 && b.departureDate.Date<=today:b.state==BookingLifeRules.CheckedOut;
                case "Canceled":return b.state==BookingLifeRules.Canceled;
                case "Waiting":return !b.isLegacy && b.state==BookingLifeRules.Expected;
                case "ArrivalsToday":return !b.isLegacy && b.state==BookingLifeRules.Expected && b.arrivingDate.Date==today;
                case "DeparturesToday":return !b.isLegacy && b.state==BookingLifeRules.CheckedIn && b.departureDate.Date==today;
                case "Overdue":return !b.isLegacy && b.state==BookingLifeRules.CheckedIn && b.departureDate.Date<today;
                case "Legacy":return b.isLegacy;
                default:return true;
            }
        }
        private void searchBookingTB_TextChanged(object sender,TextChangedEventArgs e){_bookingsView?.Refresh();}
        private void filterComboBox_SelectionChanged(object sender,SelectionChangedEventArgs e){_bookingsView?.Refresh();}
        private void ResetFilters_Click(object sender,RoutedEventArgs e){searchBookingTB.Text="";filtersCB.SelectedIndex=0;_bookingsView?.Refresh();}
        private void RefreshHistory_Click(object sender,RoutedEventArgs e){LoadBookingHistory();}
        private void Card_MouseLeftButtonDown(object sender,MouseButtonEventArgs e)
        {
            var element=sender as FrameworkElement;var row=element==null?null:element.DataContext as BookingHistoryRow;
            if(row==null)return;
            try
            {
                var window=new roomReviewWindow(row,roomReviewWindow.InfoCardMode.BookingHistory);
                var owner=Window.GetWindow(this);if(owner!=null)window.Owner=owner;
                window.ShowDialog();
            }
            catch(Exception ex){MessageBox.Show(ex.Message,"История",MessageBoxButton.OK,MessageBoxImage.Warning);}
            LoadBookingHistory();
        }
    }
}
