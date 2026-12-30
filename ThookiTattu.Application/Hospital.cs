using System.ComponentModel.DataAnnotations;
using ThookiTattu.Domain;

namespace ThookiTattu.Application;

public interface IHospitalStore
{
    IQueryable<T> All<T>() where T : class, IRecord;
    void Add<T>(T record) where T : class, IRecord;
    void Update<T>(T record) where T : class, IRecord;
    Task Commit(Func<Task> action);
}
public interface IPasswords
{
    string Hash(Staff staff, string password);
    bool Verify(Staff staff, string password);
}
public class RuleException(string message) : Exception(message);

public class Hospital(IHospitalStore store, IPasswords passwords)
{
    public T[] List<T>() where T : class, IRecord => store.All<T>().OrderByDescending(x => x.Id).ToArray();
    public bool NeedsSetup => !store.All<Staff>().Any();
    public Staff? User(int id) => store.All<Staff>().SingleOrDefault(x => x.Id == id && x.Active);
    public Staff? Authenticate(string email, string password)
    {
        var user = store.All<Staff>().SingleOrDefault(x => x.Email == email.Trim() && x.Active);
        return user != null && passwords.Verify(user, password) ? user : null;
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new RuleException(message);
    }

    T Find<T>(int id) where T : class, IRecord =>
        store.All<T>().SingleOrDefault(x => x.Id == id) ?? throw new RuleException($"Select a valid {typeof(T).Name}.");

    public Task Save<T>(T item, int actor, string? password = null, bool setup = false) where T : class, IRecord =>
        store.Commit(() =>
        {
            Validator.ValidateObject(item, new ValidationContext(item), true);
            var original = item.Id == 0 ? null : Find<T>(item.Id);
            switch (item)
            {
                case Staff s:
                    if (setup) Check(NeedsSetup && s.Id == 0 && s.Role == "Admin" && s.Active, "Setup already completed.");
                    Check(s.Id == 0 || s.Id != actor || (s.Active && s.Role == "Admin"), "You cannot disable or demote yourself.");
                    s.Email = s.Email.Trim().ToLowerInvariant();
                    Check(!store.All<Staff>().Any(x => x.Id != s.Id && x.Email == s.Email), "Email already registered.");
                    if (original is Staff previous && string.IsNullOrEmpty(password)) s.PasswordHash = previous.PasswordHash;
                    else
                    {
                        Check(password?.Length is >= 10 and <= 128, "Use a password of 10 to 128 characters.");
                        s.PasswordHash = passwords.Hash(s, password!);
                    }
                    break;
                case Patient p:
                    Check(p.BirthDate != default && p.BirthDate <= DateOnly.FromDateTime(DateTime.Today), "Enter a valid birth date.");
                    break;
                case Vital v:
                    Find<Patient>(v.PatientId);
                    Check(v.RecordedAt != default && v.RecordedAt <= DateTime.Now, "Check the recording time.");
                    break;
                case Doctor d: Find<Department>(d.DepartmentId); break;
                case Appointment a:
                    Find<Patient>(a.PatientId);
                    Find<Doctor>(a.DoctorId);
                    Check(a.StartsAt != default && a.StartsAt.Ticks % TimeSpan.TicksPerMinute == 0, "Choose a date and time to the minute.");
                    if (original is Appointment old && store.All<Consultation>().Any(c => c.AppointmentId == a.Id))
                        Check(a.PatientId == old.PatientId && a.DoctorId == old.DoctorId && a.StartsAt == old.StartsAt && a.Status == "Completed", "This visit already has a consultation.");
                    if (a.Status != "Cancelled")
                        Check(!store.All<Appointment>().Any(x => x.Id != a.Id && x.Status != "Cancelled" && x.StartsAt == a.StartsAt &&
                            (x.DoctorId == a.DoctorId || x.PatientId == a.PatientId)), "Doctor or patient is already booked at this time.");
                    break;
                case Consultation c:
                    var visit = Find<Appointment>(c.AppointmentId);
                    Check(visit.Status != "Cancelled" && (original is not Consultation prior || prior.AppointmentId == c.AppointmentId), "Select a valid visit. Existing consultations cannot be reassigned.");
                    visit.Status = "Completed";
                    store.Update(visit);
                    break;
                case Medicine m: Check(m.Expiry != default, "Enter an expiry date."); break;
                case Prescription rx:
                    Find<Consultation>(rx.ConsultationId);
                    var drug = Find<Medicine>(rx.MedicineId);
                    Check(original is not Prescription { Dispensed: true }, "Already dispensed.");
                    if (rx.Dispensed)
                    {
                        Check(drug.Stock >= rx.Quantity && drug.Expiry >= DateOnly.FromDateTime(DateTime.Today), "Insufficient stock or expired medicine.");
                        drug.Stock -= rx.Quantity;
                        store.Update(drug);
                    }
                    break;
                case Bill b:
                    Find<Patient>(b.PatientId);
                    Check(original == null && decimal.Round(b.Amount,2) == b.Amount, "Use a new bill with at most two decimal places.");
                    break;
                case Payment payment:
                    var bill = Find<Bill>(payment.BillId);
                    var paid = store.All<Payment>().Where(x => x.BillId == bill.Id).Sum(x => x.Amount);
                    Check(original == null && decimal.Round(payment.Amount,2) == payment.Amount && paid + payment.Amount <= bill.Amount, "Check the amount and remaining balance.");
                    payment.PaidAt = DateTime.Now;
                    break;
            }
            if (original == null) store.Add(item); else store.Update(item);
            return Task.CompletedTask;
        });
}
