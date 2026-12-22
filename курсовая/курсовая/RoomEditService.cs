using System;
using System.Data;
using System.Data.Entity.Infrastructure;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace курсовая
{
    internal sealed class RoomEditSnapshot
    {
        internal int RoomId { get; private set; }
        internal int Number { get; private set; }
        internal int Floor { get; private set; }
        internal int TypeId { get; private set; }
        internal int StatusId { get; private set; }
        internal string Description { get; private set; }
        internal string ImagePath { get; private set; }

        internal static RoomEditSnapshot From(rooms room)
        {
            return new RoomEditSnapshot { RoomId = room.roomId, Number = room.roomNumber,
                Floor = room.roomFloor, TypeId = room.typeId, StatusId = room.roomStatusId,
                Description = room.roomDescription, ImagePath = room.roomImage };
        }

        internal bool Matches(rooms room)
        {
            return RoomId == room.roomId && Number == room.roomNumber && Floor == room.roomFloor
                && TypeId == room.typeId && StatusId == room.roomStatusId
                && Description == room.roomDescription && ImagePath == room.roomImage;
        }
    }

    internal static class RoomEditService
    {
        internal const int MaxPhotoBytes = 10 * 1024 * 1024;

        internal static void EnsureAccess()
        {
            if (!UserSession.CanManageRooms)
                throw new UnauthorizedAccessException("Редактирование номеров доступно только администратору.");
        }

        internal static RoomEditSnapshot Load(int roomId)
        {
            EnsureAccess();
            using (var context = new hotelSystemEntities1())
            {
                var room = context.rooms.SingleOrDefault(r => r.roomId == roomId);
                if (room == null)
                    throw new InvalidOperationException("Номер больше не существует. Обновите список.");
                if (room.typeId < 1 || room.typeId > 8)
                    throw new InvalidOperationException("Тип номера не поддерживается текущей формой. Проверьте справочник типов.");
                return RoomEditSnapshot.From(room);
            }
        }

        internal static void ValidatePhoto(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxPhotoBytes)
                throw new ArgumentException("Выберите изображение размером не более 10 МБ.");
            using (var stream = new MemoryStream(bytes, false))
            {
                var image = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad);
                if (image.Frames.Count == 0)
                    throw new ArgumentException("Не удалось прочитать изображение.");
                if (image.Frames[0].PixelWidth > 12000 || image.Frames[0].PixelHeight > 12000)
                    throw new ArgumentException("Размер изображения не должен превышать 12000 пикселей по каждой стороне.");
            }
        }

        internal static void Save(RoomEditSnapshot original, int number, int floor, int typeId,
            string description, byte[] newPhoto, string photoExtension, bool acceptHistoryChange)
        {
            EnsureAccess();
            if (original == null) throw new ArgumentNullException("original");
            RoomEditRules.ParseRoomNumber(number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (floor != original.Floor && (floor < 1 || floor > 5))
                throw new ArgumentException("Выберите этаж от 1 до 5.");
            if (typeId < 1 || typeId > 8)
                throw new ArgumentException("Выберите корректные категорию и вместимость.");
            description = RoomEditRules.NormalizeDescription(description);
            // История читает текущие характеристики комнаты. Явное согласие требуется
            // даже если на момент открытия окна бронирований ещё не было.
            if ((number != original.Number || typeId != original.TypeId) && !acceptHistoryChange)
                throw new ArgumentException("Подтвердите изменение характеристик, отображаемых в истории.");

            string createdPhotoPath = null;
            string relativePhotoPath = original.ImagePath;
            bool commitAttempted = false;
            try
            {
                // Фото подготавливаем до блокировок БД; старый файл никогда не перезаписываем.
                if (newPhoto != null)
                {
                    ValidatePhoto(newPhoto);
                    string extension = (photoExtension ?? "").ToLowerInvariant();
                    if (extension != ".jpg" && extension != ".jpeg" && extension != ".png" && extension != ".bmp")
                        throw new ArgumentException("Допустимы фотографии JPG, PNG и BMP.");
                    string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RoomImages");
                    Directory.CreateDirectory(folder);
                    string name = "room_" + original.RoomId + "_" + Guid.NewGuid().ToString("N") + extension;
                    string destination = Path.Combine(folder, name);
                    relativePhotoPath = "RoomImages/" + name;
                    using (var stream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        createdPhotoPath = destination; // Удалять при ошибке можно только созданный нами файл.
                        stream.Write(newPhoto, 0, newPhoto.Length);
                    }
                }

                using (var context = new hotelSystemEntities1())
                {
                    // EF 5: транзакция EntityConnection, а не API Database.BeginTransaction из EF 6.
                    var objectContext = ((IObjectContextAdapter)context).ObjectContext;
                    objectContext.Connection.Open();
                    using (var transaction = objectContext.Connection.BeginTransaction(IsolationLevel.Serializable))
                    {
                        RoomAvailability.LockRoom(context, original.RoomId, transaction);
                        var room = context.rooms.SingleOrDefault(r => r.roomId == original.RoomId);
                        if (room == null || !original.Matches(room))
                            throw new InvalidOperationException("Номер удалён или изменён после открытия окна. Закройте окно и откройте номер заново; ваши изменения не сохранены.");
                        if (context.rooms.Any(r => r.roomId != original.RoomId && r.roomNumber == number))
                            throw new ArgumentException("Комната с таким номером уже существует.");
                        if (!context.roomTypes.Any(t => t.typeId == typeId))
                            throw new ArgumentException("Выбранный тип отсутствует в справочнике номеров.");

                        DateTime today = DateTime.Today;
                        // Единое посуточное правило: день выезда уже не занят.
                        // Все новые записи используют ту же блокировку комнаты.
                        bool hasBookings = typeId != original.TypeId &&
                            RoomAvailability.BookedIds(context,today,DateTime.MaxValue.Date,original.RoomId).Any();
                        if (RoomEditRules.IsTypeChangeBlocked(original.TypeId, typeId, hasBookings))
                            throw new ArgumentException("Нельзя менять категорию или вместимость: есть действующее текущее или будущее бронирование.");

                        room.roomNumber = number;
                        room.roomFloor = floor;
                        room.typeId = typeId;
                        room.roomDescription = description;
                        room.roomImage = relativePhotoPath;
                        // roomId, roomStatusId, бронирования, тарифы и счета не меняем.
                        context.SaveChanges();
                        commitAttempted = true;
                        transaction.Commit();
                    }
                }
            }
            catch
            {
                // При неопределённом результате COMMIT сохраняем новый файл:
                // БД могла успеть зафиксировать ссылку. Лучше лишний файл, чем потерянное фото.
                if (!commitAttempted && createdPhotoPath != null)
                {
                    try { File.Delete(createdPhotoPath); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                throw;
            }
        }
    }
}
