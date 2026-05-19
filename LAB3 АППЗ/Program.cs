using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using Microsoft.EntityFrameworkCore;

// ==========================================
// 1. ШАР DAL (DATA ACCESS LAYER - БАЗА ДАНИХ)
// ==========================================
namespace Theater.DAL
{
    public class PlayEntity
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Author { get; set; } = string.Empty;
        public string Genre { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public int TotalSeats { get; set; }
        public int AvailableSeats { get; set; }
        public decimal BasePrice { get; set; }
    }

    public class TicketEntity
    {
        public int Id { get; set; }
        public int PlayId { get; set; }
        public PlayEntity? Play { get; set; }
        public DateTime PurchaseDate { get; set; }
        public decimal PricePaid { get; set; }
        public bool IsReturned { get; set; }
    }

    public class AppDbContext : DbContext
    {
        public DbSet<PlayEntity> Plays { get; set; }
        public DbSet<TicketEntity> Tickets { get; set; }
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlite("Data Source=theater.db");
        }
    }

    public interface IRepository<T> where T : class
    {
        IEnumerable<T> GetAll();
        T? GetById(int id);
        IEnumerable<T> Find(Expression<Func<T, bool>> predicate);
        void Add(T entity);
        void Update(T entity);
    }

    public class GenericRepository<T> : IRepository<T> where T : class
    {
        private readonly DbContext _context;
        public GenericRepository(DbContext context) { _context = context; }
        public IEnumerable<T> GetAll() => _context.Set<T>().ToList();
        public T? GetById(int id) => _context.Set<T>().Find(id);
        public IEnumerable<T> Find(Expression<Func<T, bool>> pred) => _context.Set<T>().Where(pred).ToList();
        public void Add(T entity) => _context.Set<T>().Add(entity);
        public void Update(T entity) => _context.Set<T>().Update(entity);
    }

    public interface IUnitOfWork : IDisposable
    {
        IRepository<PlayEntity> Plays { get; }
        IRepository<TicketEntity> Tickets { get; }
        int SaveChanges();
    }

    public class UnitOfWork : IUnitOfWork
    {
        private readonly AppDbContext _context = new();
        public IRepository<PlayEntity> Plays { get; }
        public IRepository<TicketEntity> Tickets { get; }
        public UnitOfWork()
        {
            _context.Database.EnsureCreated();
            Plays = new GenericRepository<PlayEntity>(_context);
            Tickets = new GenericRepository<TicketEntity>(_context);
        }
        public int SaveChanges() => _context.SaveChanges();
        public void Dispose() => _context.Dispose();
    }
}

// ==========================================
// 2. ШАР BLL (BUSINESS LOGIC LAYER - ЛОГІКА)
// ==========================================
namespace Theater.BLL
{
    using Theater.DAL;

    public class PlayDTO
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Author { get; set; } = string.Empty;
        public string Genre { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public int TotalSeats { get; set; }
        public int AvailableSeats { get; set; }
        public decimal BasePrice { get; set; }
    }

    public class TicketDTO
    {
        public int Id { get; set; }
        public string PlayTitle { get; set; } = string.Empty;
        public decimal PricePaid { get; set; }
    }

    public interface ITheaterService
    {
        void AddPlay(PlayDTO dto);
        IEnumerable<PlayDTO> GetAllPlays();
        TicketDTO BuyTicket(int playId);
        void ReturnTicket(int ticketId);
        IEnumerable<TicketDTO> GetActiveTickets();
    }

    public class TheaterService : ITheaterService
    {
        private readonly IUnitOfWork _uow;
        public TheaterService(IUnitOfWork uow) { _uow = uow; }

        public void AddPlay(PlayDTO d)
        {
            _uow.Plays.Add(new PlayEntity { Title = d.Title, Author = d.Author, Genre = d.Genre, Date = d.Date, TotalSeats = d.TotalSeats, AvailableSeats = d.TotalSeats, BasePrice = d.BasePrice });
            _uow.SaveChanges();
        }

        public IEnumerable<PlayDTO> GetAllPlays() => _uow.Plays.GetAll().Select(p => new PlayDTO { Id = p.Id, Title = p.Title, Author = p.Author, Genre = p.Genre, Date = p.Date, TotalSeats = p.TotalSeats, AvailableSeats = p.AvailableSeats, BasePrice = p.BasePrice });

        public TicketDTO BuyTicket(int playId)
        {
            var play = _uow.Plays.GetById(playId) ?? throw new Exception("Виставу не знайдено!");
            if (play.AvailableSeats <= 0) throw new Exception("Немає вільних місць!");
            if (play.Date < DateTime.Now) throw new Exception("Вистава вже пройшла!");

            play.AvailableSeats--;
            var ticket = new TicketEntity { PlayId = play.Id, PurchaseDate = DateTime.Now, PricePaid = play.BasePrice, IsReturned = false };
            
            _uow.Tickets.Add(ticket);
            _uow.Plays.Update(play);
            _uow.SaveChanges();

            return new TicketDTO { Id = ticket.Id, PlayTitle = play.Title, PricePaid = ticket.PricePaid };
        }

        public void ReturnTicket(int ticketId)
        {
            var ticket = _uow.Tickets.GetById(ticketId) ?? throw new Exception("Квиток не знайдено!");
            if (ticket.IsReturned) throw new Exception("Квиток уже повернуто!");

            var play = _uow.Plays.GetById(ticket.PlayId) ?? throw new Exception("Виставу не знайдено!");
            
            // Варіант 4: Повернення не пізніше ніж за 2 дні до вистави
            if ((play.Date - DateTime.Now).TotalDays < 2) throw new Exception("Повернення неможливе! До вистави менше 2 днів.");

            ticket.IsReturned = true;
            ticket.PricePaid *= 0.8m; // Варіант 4: Повернення вартості менше на 20%
            play.AvailableSeats++;

            _uow.Tickets.Update(ticket);
            _uow.Plays.Update(play);
            _uow.SaveChanges();
        }

        public IEnumerable<TicketDTO> GetActiveTickets()
        {
            var titles = _uow.Plays.GetAll().ToDictionary(p => p.Id, p => p.Title);
            return _uow.Tickets.Find(t => !t.IsReturned).Select(t => new TicketDTO { Id = t.Id, PlayTitle = titles.GetValueOrDefault(t.PlayId, "Невідомо"), PricePaid = t.PricePaid });
        }
    }
}

// ==========================================
// 3. ШАР UI (USER INTERFACE - КОНСОЛЬ)
// ==========================================
class Program
{
    static void Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        using Theater.DAL.IUnitOfWork uow = new Theater.DAL.UnitOfWork();
        Theater.BLL.ITheaterService service = new Theater.BLL.TheaterService(uow);

        // Стартове наповнення бази даних для демонстрації
        if (!service.GetAllPlays().Any())
        {
            service.AddPlay(new Theater.BLL.PlayDTO { Title = "Гамлет", Author = "В. Шекспір", Genre = "Трагедія", Date = DateTime.Now.AddDays(5), TotalSeats = 20, BasePrice = 250 });
            service.AddPlay(new Theater.BLL.PlayDTO { Title = "Кайдашева сім'я", Author = "І. Нечуй-Левицький", Genre = "Комедія", Date = DateTime.Now.AddDays(3), TotalSeats = 15, BasePrice = 200 });
        }

        while (true)
        {
            Console.Clear();
            Console.WriteLine("========================================");
            Console.WriteLine("       СИСТЕМА: ТЕАТРАЛЬНА КАСА         ");
            Console.WriteLine("========================================");
            Console.WriteLine("1. Переглянути афішу вистав");
            Console.WriteLine("2. Купити квиток");
            Console.WriteLine("3. Повернути квиток (Штраф 20%)");
            Console.WriteLine("4. Переглянути мої квитки");
            Console.WriteLine("0. Вихід");
            Console.Write("\nОберіть дію: ");
            string? input = Console.ReadLine();

            try
            {
                if (input == "1")
                {
                    Console.WriteLine("\n--- АФІША ВИСТАВ ---");
                    foreach (var p in service.GetAllPlays())
                        Console.WriteLine($"ID: {p.Id} | \"{p.Title}\" ({p.Author}) | Місць: {p.AvailableSeats}/{p.TotalSeats} | Ціна: {p.BasePrice} грн | Дата: {p.Date:dd.MM.yyyy}");
                }
                else if (input == "2")
                {
                    Console.Write("\nВведіть ID вистави: ");
                    int id = int.Parse(Console.ReadLine() ?? "0");
                    var t = service.BuyTicket(id);
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine($"Успішно! Квиток №{t.Id} на виставу \"{t.PlayTitle}\" куплено.");
                    Console.ResetColor();
                }
                else if (input == "3")
                {
                    Console.Write("\nВведіть ID квитка для скасування: ");
                    int id = int.Parse(Console.ReadLine() ?? "0");
                    service.ReturnTicket(id);
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine("Квиток повернуто! Повернено 80% вартості через правила каси.");
                    Console.ResetColor();
                }
                else if (input == "4")
                {
                    Console.WriteLine("\n--- ВАШІ АКТИВНІ КВИТКИ ---");
                    var tkts = service.GetActiveTickets();
                    if (!tkts.Any()) Console.WriteLine("У вас немає активних квитків.");
                    foreach (var t in tkts) Console.WriteLine($"Квиток №{t.Id} | Вистава: \"{t.PlayTitle}\" | Сплачено: {t.PricePaid} грн");
                }
                else if (input == "0") return;
            }
            catch (Exception ex) 
            { 
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"Помилка: {ex.Message}"); 
                Console.ResetColor();
            }
            Console.WriteLine("\nНатисніть будь-яку клавішу для продовження...");
            Console.ReadKey();
        }
    }
}