using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace курсовая
{
    public partial class editRoomWindow : Window
    {
        private readonly int _roomId;
        private RoomEditSnapshot _original;
        private byte[] _photo;
        private string _photoExtension;
        private bool _saved;
        private bool _loadingAttempted;

        public editRoomWindow(int roomId)
        {
            InitializeComponent();
            _roomId = roomId;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_loadingAttempted) return;
            _loadingAttempted = true;
            try
            {
                _original = RoomEditService.Load(_roomId);
                for (int i = 1; i <= 5; i++) floorCB.Items.Add(i);
                // Существующие нестандартные этажи не меняем принудительно.
                if (!floorCB.Items.Contains(_original.Floor)) floorCB.Items.Add(_original.Floor);
                for (int i = 1; i <= 4; i++) capacityCB.Items.Add(i);
                categoryCB.Items.Add("Обычный");
                categoryCB.Items.Add("VIP");
                roomNumberTB.Text = _original.Number.ToString(CultureInfo.InvariantCulture);
                floorCB.SelectedItem = _original.Floor;
                capacityCB.SelectedItem = (_original.TypeId - 1) % 4 + 1;
                categoryCB.SelectedIndex = _original.TypeId > 4 ? 1 : 0;
                descriptionTB.Text = _original.Description ?? "";
                ShowOriginalPhoto();
                editorPanel.IsEnabled = true;
                saveBtn.IsEnabled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось открыть номер.\n" + ex.Message,
                    "Редактирование номера", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        private void ShowOriginalPhoto()
        {
            photoPreview.Source = new RoomImageConverter().Convert(_original.ImagePath,
                typeof(ImageSource), null, CultureInfo.CurrentCulture) as ImageSource;
        }

        private void ChoosePhoto_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = "Фотографии|*.jpg;*.jpeg;*.png;*.bmp", CheckFileExists = true };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                byte[] bytes;
                // Один файловый дескриптор: проверяем размер и читаем тот же файл.
                using (var stream = new FileStream(dialog.FileName, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length == 0 || stream.Length > RoomEditService.MaxPhotoBytes)
                        throw new ArgumentException("Размер фотографии должен быть от 1 байта до 10 МБ.");
                    using (var buffer = new MemoryStream())
                    {
                        stream.CopyTo(buffer);
                        bytes = buffer.ToArray();
                    }
                }
                RoomEditService.ValidatePhoto(bytes);
                BitmapImage preview;
                using (var stream = new MemoryStream(bytes, false))
                {
                    preview = new BitmapImage();
                    preview.BeginInit();
                    preview.CacheOption = BitmapCacheOption.OnLoad;
                    preview.StreamSource = stream;
                    preview.EndInit();
                    preview.Freeze();
                }
                _photo = bytes;
                _photoExtension = Path.GetExtension(dialog.FileName);
                photoPreview.Source = preview;
                photoInfo.Text = Path.GetFileName(dialog.FileName) + " — ещё не сохранено";
                resetPhotoBtn.IsEnabled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Фото не выбрано.\n" + ex.Message, "Фотография",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ResetPhoto_Click(object sender, RoutedEventArgs e)
        {
            _photo = null;
            _photoExtension = null;
            ShowOriginalPhoto();
            photoInfo.Text = "Без замены сохраняется прежнее фото.";
            resetPhotoBtn.IsEnabled = false;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            saveBtn.IsEnabled = false;
            try
            {
                if (_original == null) return;
                if (floorCB.SelectedItem == null || capacityCB.SelectedItem == null || categoryCB.SelectedIndex < 0)
                    throw new ArgumentException("Выберите этаж, вместимость и категорию.");
                int number = RoomEditRules.ParseRoomNumber(roomNumberTB.Text);
                int type = RoomEditRules.GetTypeId((int)capacityCB.SelectedItem, categoryCB.SelectedIndex == 1);
                string description = RoomEditRules.NormalizeDescription(descriptionTB.Text);
                bool acceptHistory = false;
                if (number != _original.Number || type != _original.TypeId)
                {
                    acceptHistory = MessageBox.Show(this,
                        "История бронирований использует текущие сведения о комнате. Изменённые номер комнаты и характеристики будут отображаться и в связанных старых записях. Счета пересчитаны не будут.\n\nПродолжить?",
                        "Изменение сведений о номере", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                        MessageBoxResult.No) == MessageBoxResult.Yes;
                    if (!acceptHistory) return;
                }
                RoomEditService.Save(_original, number, (int)floorCB.SelectedItem, type, description,
                    _photo, _photoExtension, acceptHistory);
                _saved = true;
                DialogResult = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Сохранение не подтверждено.\n" + ex.Message
                    + "\n\nПри ошибке соединения проверьте данные повторным открытием номера.",
                    "Редактирование номера", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { saveBtn.IsEnabled = _original != null; }
        }

        private bool HasChanges()
        {
            if (_original == null) return false;
            return roomNumberTB.Text != _original.Number.ToString(CultureInfo.InvariantCulture)
                || !Equals(floorCB.SelectedItem, _original.Floor)
                || !Equals(capacityCB.SelectedItem, (_original.TypeId - 1) % 4 + 1)
                || categoryCB.SelectedIndex != (_original.TypeId > 4 ? 1 : 0)
                || descriptionTB.Text != (_original.Description ?? "") || _photo != null;
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (!_saved && HasChanges())
                e.Cancel = MessageBox.Show(this, "Закрыть окно без сохранения изменений?", "Отмена",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) { Close(); }
    }
}
