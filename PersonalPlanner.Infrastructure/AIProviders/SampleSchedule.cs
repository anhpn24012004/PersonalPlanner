using System.Globalization;
using PersonalPlanner.Application.Models;

namespace PersonalPlanner.Infrastructure.AIProviders;

public static class SampleSchedule
{
    public static DateOnly Day { get; } = new(2026, 12, 7);

    public static AiDocument Build(DateOnly day, string zone)
    {
        AiItem Item(string start, string end, string title, string category = "Sinh hoạt", string type = "Personal", AiTopic[]? topics = null)
            => BuildItem(day, zone, start, end, title, category, type, topics ?? []);
        return new("1.0", day, zone, "Ngày xây dựng nền tảng",
        "IELTS 3 giờ · SQL 2 giờ · .NET 3 giờ · OOP 1 giờ", [],
        [
            Item("07:00","07:15","Thức dậy, vệ sinh cá nhân"),
            Item("07:15","07:30","Tập thể dục"),
            Item("07:30","08:00","Ăn sáng"),
            Item("08:00","09:30","IELTS – Ca 1","IELTS","Study",
                [Topic("Tìm hiểu IELTS",10,"IELTS có bốn kỹ năng Listening, Reading, Writing và Speaking.","Academic và General Training có phần Reading và Writing khác nhau.","Ghi tên bốn kỹ năng."),
                 Topic("Bảng phiên âm IPA",20,"IPA thể hiện âm, ví dụ /iː/ và /ɪ/.","So sánh sheep và ship.","Ghi âm hai cặp âm."),
                 Topic("20 từ vựng giới thiệu bản thân",20,"Chia từ theo nhóm cá nhân và sở thích.","name, age, hometown, city, country, address, family, parents, brother, sister, student, school, work, hobby, music, reading, sport, friend, language, goal.","Viết 5 câu với nhóm từ."),
                 Topic("Đại từ nhân xưng và to be",20,"I am; you/we/they are; he/she/it is.","I am a student.","Đặt 3 câu với am, is, are."),
                 Topic("Đặt câu đơn",15,"Câu cơ bản gồm chủ ngữ và động từ.","My sister is a student.","Viết 5 câu giới thiệu."),
                 Topic("Ôn tập",5,"Nhắc lại kiến thức bằng cách tự trả lời câu hỏi.","Đọc đoạn giới thiệu đã viết.","Đánh dấu từ còn quên.")]),
            Item("09:30","09:45","Nghỉ ngơi","Nghỉ ngơi","Rest"),
            Item("09:45","10:45","SQL – Lý thuyết","SQL","Study",
                [Topic("Database, DBMS, RDBMS",15,"DBMS quản lý cơ sở dữ liệu. RDBMS tổ chức dữ liệu thành các quan hệ.","SQL Server là một RDBMS.","Phân biệt cơ sở dữ liệu và hệ quản trị."),
                 Topic("Table, Row, Column và kiểu dữ liệu",15,"Bảng có hàng và cột. Kiểu dữ liệu giới hạn giá trị.","Tên: nvarchar; tuổi: int.","Chọn kiểu cho dữ liệu sinh viên."),
                 Topic("Primary Key, Foreign Key, NULL",15,"Khóa chính xác định duy nhất hàng. Khóa ngoại tham chiếu một khóa.","Student.ClassId tham chiếu Class.Id.","Vẽ quan hệ lớp–sinh viên."),
                 Topic("DDL, DML, DQL, DCL, TCL",15,"DDL định nghĩa cấu trúc. DML sửa dữ liệu. DQL truy vấn. DCL phân quyền. TCL quản lý giao dịch.","CREATE TABLE, INSERT, SELECT, GRANT, COMMIT.","Phân loại 5 câu lệnh.")]),
            Item("10:45","11:00","Giải lao","Nghỉ ngơi","Rest"),
            Item("11:00","12:00","SQL – Thực hành","SQL","Study",
                [Topic("CREATE DATABASE, CREATE TABLE",15,"DDL tạo cơ sở dữ liệu và bảng.","Định nghĩa bảng Students.","Thiết kế database quản lý sinh viên.","SQL","CREATE DATABASE StudentPractice;\n-- Chọn StudentPractice rồi chạy lệnh tiếp theo.\nCREATE TABLE Students (Id int PRIMARY KEY, Name nvarchar(100) NOT NULL);"),
                 Topic("INSERT",15,"INSERT thêm bản ghi vào bảng.","Thêm sinh viên có tên tiếng Việt.","Thêm ba sinh viên.","SQL","INSERT INTO Students (Id, Name) VALUES (1, N'An');"),
                 Topic("SELECT, WHERE, ORDER BY",15,"WHERE lọc hàng. ORDER BY sắp xếp kết quả.","Lấy sinh viên theo mã.","Truy vấn và sắp xếp theo tên.","SQL","SELECT Id, Name FROM Students WHERE Id >= 1 ORDER BY Name;"),
                 Topic("UPDATE, DELETE, ALTER TABLE",15,"UPDATE sửa hàng. DELETE xóa hàng. ALTER TABLE đổi cấu trúc.","Dùng WHERE để giới hạn thao tác.","Sửa và xóa một sinh viên trong database thực hành.","SQL","ALTER TABLE Students ADD Email nvarchar(200) NULL;\nUPDATE Students SET Email = N'an@example.com' WHERE Id = 1;\nDELETE FROM Students WHERE Id = 1;")]),
            Item("12:00","12:45","Ăn trưa"),
            Item("12:45","13:30","Ngủ trưa","Ngủ","Sleep"),
            Item("13:30","14:00","Thư giãn","Nghỉ ngơi","Rest"),
            Item("14:00","15:30",".NET – Ca 1",".NET","Study",
                [Topic("Tổng quan C# và .NET",15,"C# là ngôn ngữ; .NET cung cấp nền tảng thực thi và thư viện.","Ứng dụng console có thể viết bằng C#.","Giải thích vai trò mỗi phần."),
                 Topic("SDK, Runtime, CLR",15,"SDK dùng để build; runtime và CLR chạy mã .NET.","dotnet --info hiển thị SDK và runtime.","Chỉ ra SDK hiện có trên máy."),
                 Topic("Console Application",15,"Console hiển thị và nhận dữ liệu dạng văn bản.","In lời chào.","Viết chương trình in tên.","C#","Console.WriteLine(\"Xin chào\");"),
                 Topic("Biến, hằng số và kiểu dữ liệu",20,"Biến chứa giá trị; const là hằng xác định khi biên dịch.","int age = 20; const int Max = 100;","Chọn kiểu cho tên, tuổi, điểm."),
                 Topic("Toán tử và nhập xuất",15,"ReadLine trả về chuỗi. Toán tử xử lý giá trị.","Tính tổng hai số.","Đọc tên và in lời chào có định dạng."),
                 Topic("Ép kiểu và bài tập",10,"TryParse kiểm tra dữ liệu nhập mà không ném lỗi vì định dạng.","Nhập tuổi từ bàn phím.","Xử lý cả khi người dùng nhập chữ.","C#","if (int.TryParse(Console.ReadLine(), out var age))\n    Console.WriteLine($\"Tuổi: {age}\");")]),
            Item("15:30","15:45","Giải lao","Nghỉ ngơi","Rest"),
            Item("15:45","17:15",".NET – Ca 2",".NET","Study",
                [Topic("If, else, switch",20,"Điều kiện quyết định nhánh được thực thi.","Xếp loại điểm theo ngưỡng.","Viết bộ phân loại điểm."),
                 Topic("For, while, do while",20,"Dùng vòng lặp để lặp tác vụ; do while chạy ít nhất một lần.","Tính tổng từ 1 đến n.","Viết ba phiên bản vòng lặp."),
                 Topic("Array và List",20,"Array có chiều dài cố định; List có thể thay đổi kích thước.","Thêm sinh viên vào danh sách.","Tìm số lớn nhất trong danh sách."),
                 Topic("Method, tham số, kiểu trả về",15,"Phương thức đóng gói phép xử lý có tham số và kết quả.","Phương thức cộng hai số.","Viết method tính trung bình.","C#","static int Add(int left, int right) => left + right;"),
                 Topic("Bài tập tổng hợp",15,"Tách xử lý dữ liệu và nhập xuất thành các hàm nhỏ.","Danh sách điểm sinh viên.","Viết menu nhập, liệt kê và tính điểm trung bình.")]),
            Item("17:15","18:30","Tắm rửa, ăn tối, sinh hoạt"),
            Item("18:30","19:30","OOP","OOP","Study",
                [Topic("Tổng quan OOP",10,"OOP mô hình hóa dữ liệu và hành vi thành đối tượng.","Sinh viên có tên và hành vi giới thiệu.","Liệt kê dữ liệu và hành vi của một môn học."),
                 Topic("Class và Object",10,"Class mô tả kiểu; object là một thể hiện.","Hai sinh viên có thể cùng kiểu Student.","Khởi tạo hai Student."),
                 Topic("Field, Property, Method, Constructor",10,"Constructor thiết lập trạng thái ban đầu. Property cung cấp cách truy cập dữ liệu.","Student nhận tên khi khởi tạo.","Tạo constructor và property Name."),
                 Topic("Bốn tính chất OOP",15,"Đóng gói, kế thừa, đa hình và trừu tượng là bốn khái niệm chính.","Các kiểu con ghi đè cùng phương thức giới thiệu.","Nêu ví dụ cho từng tính chất."),
                 Topic("Bài tập tạo class Student",15,"Giữ dữ liệu phù hợp với các quy tắc của đối tượng.","Khởi tạo Student với tên.","Thêm mã sinh viên và hàm giới thiệu.","C#","public sealed class Student(string name)\n{\n    public string Name { get; } = name;\n    public string Introduce() => $\"Tôi là {Name}\";\n}")]),
            Item("19:30","19:45","Giải lao","Nghỉ ngơi","Rest"),
            Item("19:45","21:15","IELTS – Ca 2","IELTS","Study",
                [Topic("Ôn từ vựng",10,"Ôn bằng cách chủ động nhớ nghĩa và tự đặt câu.","Dùng hometown trong một câu.","Viết lại 10 từ không nhìn đáp án."),
                 Topic("Listening A1",20,"Nghe ý chính trước, ghi chi tiết ở lượt sau.","Tìm tên và số tuổi trong đoạn giới thiệu.","Nghe hai lượt và chép ba chi tiết."),
                 Topic("Speaking",20,"Dùng câu ngắn rõ ràng để giới thiệu.","I live in Ho Chi Minh City.","Ghi âm 45 giây và nghe lại."),
                 Topic("Reading",15,"Đọc lướt để tìm chủ đề rồi đọc lại chi tiết.","Xác định chủ ngữ trong một đoạn đơn giản.","Trả lời 3 câu hỏi đọc hiểu."),
                 Topic("Writing",20,"Mỗi câu cần chủ ngữ và động từ. Kiểm tra dấu câu.","My hobby is reading.","Viết đoạn tự giới thiệu 5 câu."),
                 Topic("Tổng kết lỗi sai",5,"Ghi lại lỗi và cách sửa.","I is → I am.","Sửa hai lỗi hay lặp.")]),
            Item("21:15","21:30","Tổng kết kiến thức"),
            Item("21:30","22:30","Giải trí","Nghỉ ngơi","Rest"),
            Item("22:30","23:00","Chuẩn bị đi ngủ"),
            Item("23:00","07:00","Ngủ","Ngủ","Sleep"),
        ]);
    }

    private static AiTopic Topic(string title, int minutes, string theory, string example, string exercise,
        string? language = null, string? code = null) =>
        new(title, minutes, theory, example, language, code, [exercise], [$"Giải thích được: {title}."]);

    private static AiItem BuildItem(DateOnly day, string zone, string start, string end, string title,
        string category, string type, AiTopic[] topics)
    {
        var a = day.ToDateTime(TimeOnly.ParseExact(start, "HH:mm", CultureInfo.InvariantCulture));
        var b = day.ToDateTime(TimeOnly.ParseExact(end, "HH:mm", CultureInfo.InvariantCulture));
        if (b <= a) b = b.AddDays(1);
        var tz = PlannerTime.Zone(zone);
        var from = new DateTimeOffset(PlannerTime.ToUtc(a, zone), TimeSpan.Zero).ToOffset(tz.GetUtcOffset(a));
        var through = new DateTimeOffset(PlannerTime.ToUtc(b, zone), TimeSpan.Zero).ToOffset(tz.GetUtcOffset(b));
        return new(title, category, type, from.ToString("yyyy-MM-dd'T'HH:mm:sszzz"), through.ToString("yyyy-MM-dd'T'HH:mm:sszzz"),
            (int)(through - from).TotalMinutes, type == "Study" ? "High" : "Medium", "",
            topics.Length == 0 ? [] : [$"Thực hành và tự kiểm tra nội dung {category} của ca."],
            topics, topics.Length == 0 ? [] : ["Hoàn thành bài tập và ghi lại điểm cần ôn."], [], "");
    }
}
