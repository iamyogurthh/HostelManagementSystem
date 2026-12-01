using HostelManagementSystem.Database;
using HostelManagementSystem.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace HostelManagementSystem.Utilities
{
    public static class StudentSeeder
    {
        private const int StudentCount = 10000;
        private const int FloorsPerHostel = 12;
        private const int RoomsPerFloor = 100;
        private const string DayStudentCategoryName = "Day ကျောင်းသား";
        private const string DistanceStudentCategoryName = "အဝေးသင် ကျောင်းသား";
        private const string TwoPersonRoomTypeName = "၂ ယောက်ခန်း";
        private const string FourPersonRoomTypeName = "၄ယောက်ခန်း";
        private const string DefaultStudentImage =
            "pack://application:,,,/Image/DefaultImages/default_student.png";

        public static async Task SeedAsync(
            AppDbContext db,
            string photoDirectory)
        {
            var categories = await EnsureStudentCategoriesAsync(db);
            var roomTypes = await EnsureRoomTypesAsync(db);
            var rooms = await EnsureHostelsAsync(db, roomTypes);

            var existingStudentCount = await db.Students.CountAsync();
            if (existingStudentCount < StudentCount)
            {
                var imagePaths = LoadStudentImages(photoDirectory);
                var studentsToCreate = StudentCount - existingStudentCount;
                var students = new List<Student>(studentsToCreate);

                for (var index = existingStudentCount + 1; index <= StudentCount; index++)
                {
                    var category = index % 2 == 0
                        ? categories[DayStudentCategoryName]
                        : categories[DistanceStudentCategoryName];

                    students.Add(CreateStudent(category.Id, imagePaths));
                }

                db.Students.AddRange(students);
                await db.SaveChangesAsync();
            }

            var allStudents = await db.Students
                .OrderBy(s => s.Id)
                .ToListAsync();
            await NormalizeGendersAndEnsureAcademicRecordsAsync(db, allStudents);
            await AssignStudentsToRoomsAsync(db, allStudents, rooms);
        }

        private static async Task<Dictionary<string, StudentCategory>> EnsureStudentCategoriesAsync(
            AppDbContext db)
        {
            var categoryNames = new[]
            {
                DayStudentCategoryName,
                DistanceStudentCategoryName
            };
            var categories = await db.StudentCategories
                .Where(c => categoryNames.Contains(c.Name))
                .ToDictionaryAsync(c => c.Name);

            foreach (var categoryName in categoryNames)
            {
                if (categories.ContainsKey(categoryName))
                {
                    continue;
                }

                var category = new StudentCategory
                {
                    Name = categoryName,
                    Description = categoryName == DayStudentCategoryName
                        ? "Day students"
                        : "Distance-learning students"
                };

                db.StudentCategories.Add(category);
                categories[categoryName] = category;
            }

            if (db.ChangeTracker.HasChanges())
            {
                await db.SaveChangesAsync();
            }

            return categories;
        }

        private static async Task<Dictionary<string, RoomType>> EnsureRoomTypesAsync(
            AppDbContext db)
        {
            var roomTypeNames = new[]
            {
                TwoPersonRoomTypeName,
                FourPersonRoomTypeName
            };
            var roomTypes = await db.RoomTypes
                .Where(r => roomTypeNames.Contains(r.Name))
                .ToDictionaryAsync(r => r.Name);

            foreach (var roomTypeName in roomTypeNames)
            {
                if (roomTypes.ContainsKey(roomTypeName))
                {
                    continue;
                }

                var roomType = new RoomType
                {
                    Name = roomTypeName,
                    Description = roomTypeName == TwoPersonRoomTypeName
                        ? "Room for two students"
                        : "Room for four students"
                };

                db.RoomTypes.Add(roomType);
                roomTypes[roomTypeName] = roomType;
            }

            if (db.ChangeTracker.HasChanges())
            {
                await db.SaveChangesAsync();
            }

            return roomTypes;
        }

        private static async Task<List<Room>> EnsureHostelsAsync(
            AppDbContext db,
            IReadOnlyDictionary<string, RoomType> roomTypes)
        {
            var buildingNames = Enumerable.Range(1, 3)
                .Select(index => $"Hostel {index}")
                .ToArray();
            var buildings = await db.Buildings
                .Where(b => buildingNames.Contains(b.Name))
                .ToDictionaryAsync(b => b.Name);

            foreach (var buildingName in buildingNames)
            {
                if (buildings.ContainsKey(buildingName))
                {
                    continue;
                }

                var building = new Building
                {
                    Name = buildingName
                };

                db.Buildings.Add(building);
                buildings[buildingName] = building;
            }

            await db.SaveChangesAsync();

            var buildingIds = buildings.Values.Select(b => b.Id).ToArray();
            var floors = await db.Floors
                .Where(f => buildingIds.Contains(f.BuildingId))
                .ToListAsync();

            foreach (var building in buildings.Values)
            {
                var buildingFloors = floors
                    .Where(f => f.BuildingId == building.Id)
                    .OrderBy(f => f.Id)
                    .ToList();

                for (var floorNumber = 1; floorNumber <= FloorsPerHostel; floorNumber++)
                {
                    if (floorNumber <= buildingFloors.Count)
                    {
                        buildingFloors[floorNumber - 1].Name = $"Floor {floorNumber}";
                        continue;
                    }

                    db.Floors.Add(new Floor
                    {
                        BuildingId = building.Id,
                        Name = $"Floor {floorNumber}"
                    });
                }
            }

            await db.SaveChangesAsync();

            var allFloors = await db.Floors
                .Where(f => buildingIds.Contains(f.BuildingId))
                .ToListAsync();
            var floorIds = allFloors.Select(f => f.Id).ToArray();
            var existingRooms = await db.Rooms
                .Where(r => floorIds.Contains(r.FloorId))
                .ToListAsync();

            foreach (var floor in allFloors)
            {
                var floorRooms = existingRooms
                    .Where(r => r.FloorId == floor.Id)
                    .OrderBy(r => r.Id)
                    .ToList();

                for (var roomNumber = 1; roomNumber <= RoomsPerFloor; roomNumber++)
                {
                    if (roomNumber <= floorRooms.Count)
                    {
                        floorRooms[roomNumber - 1].Name = $"Room {roomNumber}";
                        continue;
                    }

                    var isTwoPersonRoom = roomNumber <= RoomsPerFloor / 2;
                    db.Rooms.Add(new Room
                    {
                        FloorId = floor.Id,
                        RoomTypeId = isTwoPersonRoom
                            ? roomTypes[TwoPersonRoomTypeName].Id
                            : roomTypes[FourPersonRoomTypeName].Id,
                        Name = $"Room {roomNumber}",
                        Capacity = isTwoPersonRoom ? 2 : 4
                    });
                }
            }

            await db.SaveChangesAsync();

            return await db.Rooms
                .Where(r => floorIds.Contains(r.FloorId))
                .Include(r => r.Floor)
                .ThenInclude(f => f.Building)
                .Include(r => r.Accommodations)
                .OrderBy(r => r.Floor.BuildingId)
                .ThenBy(r => r.FloorId)
                .ThenBy(r => r.Id)
                .ToListAsync();
        }

        private static async Task AssignStudentsToRoomsAsync(
            AppDbContext db,
            IReadOnlyList<Student> students,
            IReadOnlyList<Room> rooms)
        {
            var assignedStudentIds = await db.StudentAccommodations
                .Where(a => a.IsActive && a.EndDate == null)
                .Select(a => a.StudentId)
                .ToHashSetAsync();
            var roomGroups = rooms
                .GroupBy(r => r.Floor.BuildingId)
                .Select(group => group
                    .OrderBy(r => r.FloorId)
                    .ThenBy(r => r.Id)
                    .ToList())
                .ToList();
            var occupancy = rooms.ToDictionary(
                room => room.Id,
                room => room.Accommodations.Count(a => a.IsActive && a.EndDate == null));
            var groupIndex = 0;
            var accommodationCount = 0;

            foreach (var student in students)
            {
                if (assignedStudentIds.Contains(student.Id))
                {
                    continue;
                }

                Room? availableRoom = null;
                for (var attempt = 0; attempt < roomGroups.Count; attempt++)
                {
                    var group = roomGroups[(groupIndex + attempt) % roomGroups.Count];
                    availableRoom = group.FirstOrDefault(room =>
                        occupancy[room.Id] < room.Capacity);

                    if (availableRoom != null)
                    {
                        groupIndex = (groupIndex + attempt + 1) % roomGroups.Count;
                        break;
                    }
                }

                if (availableRoom == null)
                {
                    throw new InvalidOperationException(
                        "There is not enough seeded room capacity for all students.");
                }

                db.StudentAccommodations.Add(new StudentAccommodation
                {
                    StudentId = student.Id,
                    RoomId = availableRoom.Id,
                    StartDate = DateOnly.FromDateTime(DateTime.Today),
                    IsActive = true
                });
                occupancy[availableRoom.Id]++;
                assignedStudentIds.Add(student.Id);
                accommodationCount++;
            }

            if (accommodationCount > 0)
            {
                await db.SaveChangesAsync();
            }
        }

        private static async Task NormalizeGendersAndEnsureAcademicRecordsAsync(
            AppDbContext db,
            IReadOnlyList<Student> students)
        {
            foreach (var student in students)
            {
                if (string.Equals(student.Gender, "Male", StringComparison.OrdinalIgnoreCase))
                {
                    student.Gender = "ကျား";
                }
                else if (string.Equals(student.Gender, "Female", StringComparison.OrdinalIgnoreCase))
                {
                    student.Gender = "မ";
                }
            }

            var studentIds = students.Select(s => s.Id).ToArray();
            var studentsWithAcademicRecords = await db.StudentAcademicRecords
                .Where(record => studentIds.Contains(record.StudentId))
                .Select(record => record.StudentId)
                .Distinct()
                .ToHashSetAsync();
            var attendedYear = $"{DateTime.Today.Year}-{DateTime.Today.Year + 1}";

            foreach (var student in students)
            {
                if (studentsWithAcademicRecords.Contains(student.Id))
                {
                    continue;
                }

                var academicYearLevel = AcademicYearLevels[
                    Random.Shared.Next(AcademicYearLevels.Length)];

                db.StudentAcademicRecords.Add(new StudentAcademicRecord
                {
                    StudentId = student.Id,
                    AcademicYearLevel = academicYearLevel,
                    AttemptNumber = Random.Shared.Next(1, 3),
                    RollNumber = $"STU-{student.Id:000000}",
                    AttendedYear = attendedYear,
                    IsHonours = academicYearLevel.Contains("ဂုဏ်ထူးတန်း", StringComparison.Ordinal),
                    CreatedAt = DateTime.Now
                });
            }

            if (db.ChangeTracker.HasChanges())
            {
                await db.SaveChangesAsync();
            }
        }

        private static Student CreateStudent(
            int studentCategoryId,
            IReadOnlyList<string> imagePaths)
        {
            var gender = Random.Shared.Next(2) == 0 ? "ကျား" : "မ";
            var firstName = gender == "ကျား"
                ? MaleNames[Random.Shared.Next(MaleNames.Length)]
                : FemaleNames[Random.Shared.Next(FemaleNames.Length)];
            var lastName = LastNames[Random.Shared.Next(LastNames.Length)];

            return new Student
            {
                StudentCategoryId = studentCategoryId,
                Name = $"{firstName} {lastName}",
                Img = imagePaths.Count == 0
                    ? DefaultStudentImage
                    : imagePaths[Random.Shared.Next(imagePaths.Count)],
                Birthday = RandomBirthday(),
                NRC = RandomNrc(),
                Student_ph = RandomPhoneNumber(),
                Parent_ph = RandomPhoneNumber(),
                Address = Addresses[Random.Shared.Next(Addresses.Length)],
                Gender = gender,
                Major = Majors[Random.Shared.Next(Majors.Length)],
                Father_name = $"U {LastNames[Random.Shared.Next(LastNames.Length)]}",
                Mother_name = $"Daw {LastNames[Random.Shared.Next(LastNames.Length)]}",
                Father_NRC = string.Empty,
                Mother_NRC = string.Empty,
                NRC_img_front = null,
                NRC_img_back = null,
                High_school_certificate_img = null,
                High_school_roll_no = null,
                High_school_name = null,
                High_school_city = null,
                IsActive = true,
                CreatedAt = DateTime.Now
            };
        }

        private static List<string> LoadStudentImages(string photoDirectory)
        {
            var imageManager = new ImageManager();
            var imagePaths = new List<string>();

            for (var index = 1; index <= 12; index++)
            {
                var sourcePath = Path.Combine(photoDirectory, $"student{index}.png");
                if (!File.Exists(sourcePath))
                {
                    continue;
                }

                var savedPath = imageManager.SaveImage(
                    sourcePath,
                    string.Empty,
                    "StudentImages",
                    DefaultStudentImage);

                if (!string.Equals(savedPath, DefaultStudentImage, StringComparison.OrdinalIgnoreCase))
                {
                    imagePaths.Add(savedPath);
                }
            }

            return imagePaths;
        }

        private static DateTime RandomBirthday()
        {
            var start = new DateTime(1995, 1, 1);
            var end = new DateTime(2007, 1, 1);
            var days = (end - start).Days;

            return start.AddDays(Random.Shared.Next(days));
        }

        private static string RandomPhoneNumber() =>
            $"09{Random.Shared.Next(100000000, 1000000000)}";

        private static string RandomNrc()
        {
            var township = NrcManager.Instance.AllTownships
                .Where(t => !string.IsNullOrWhiteSpace(t.CodeEng))
                .ToArray();
            var selectedTownship = township[Random.Shared.Next(township.Length)];

            return $"{selectedTownship.RegionCode}/{selectedTownship.CodeEng}(N){Random.Shared.Next(100000, 1000000):000000}";
        }

        private static readonly string[] MaleNames =
        {
            "Aung", "Htet", "Kaung", "Min", "Nay", "Pyae", "Sai", "Than", "Thura", "Zaw"
        };

        private static readonly string[] FemaleNames =
        {
            "Ei", "Hnin", "Khin", "May", "Moe", "Nandar", "Phyu", "Su", "Thazin", "Wutyi"
        };

        private static readonly string[] LastNames =
        {
            "Aung", "Hlaing", "Kyaw", "Lin", "Maung", "Myint", "Oo", "Tun", "Win", "Yar"
        };

        private static readonly string[] Majors =
        {
            "Computer Science", "Business Management", "Civil Engineering",
            "Electrical Engineering", "English", "Mathematics", "Physics", "Chemistry"
        };

        private static readonly string[] Addresses =
        {
            "Yangon", "Mandalay", "Naypyidaw", "Bago", "Mawlamyine",
            "Taunggyi", "Pathein", "Monywa", "Hpa-An", "Myitkyina"
        };

        private static readonly string[] AcademicYearLevels =
        {
            "ပထမနှစ်", "ဒုတိယနှစ်", "တတိယနှစ်", "စတုတ္ထနှစ်", "ပဉ္စမနှစ်",
            "ပထမနှစ်-ဂုဏ်ထူးတန်း", "ဒုတိယနှစ်-ဂုဏ်ထူးတန်း",
            "တတိယနှစ်-ဂုဏ်ထူးတန်း", "မဟာတန်း"
        };
    }
}
