using Microsoft.EntityFrameworkCore;
using ThookiTattu.Domain;
using ThookiTattu.Application;

namespace ThookiTattu.Infrastructure;

public class HospitalDb(DbContextOptions<HospitalDb> options) : DbContext(options), IHospitalStore
{
    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Staff>().HasIndex(x => x.Email).IsUnique();
        model.Entity<Department>().HasIndex(x => x.Name).IsUnique();
        model.Entity<Doctor>().HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId);
        model.Entity<Vital>().HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId);
        model.Entity<Appointment>().HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId);
        model.Entity<Appointment>().HasOne<Doctor>().WithMany().HasForeignKey(x => x.DoctorId);
        model.Entity<Consultation>().HasOne<Appointment>().WithMany().HasForeignKey(x => x.AppointmentId);
        model.Entity<Consultation>().HasIndex(x => x.AppointmentId).IsUnique();
        model.Entity<Prescription>().HasOne<Consultation>().WithMany().HasForeignKey(x => x.ConsultationId);
        model.Entity<Prescription>().HasOne<Medicine>().WithMany().HasForeignKey(x => x.MedicineId);
        model.Entity<Bill>().HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId);
        model.Entity<Payment>().HasOne<Bill>().WithMany().HasForeignKey(x => x.BillId);
        model.Entity<Bill>().Property(x => x.Amount).HasPrecision(18,2);
        model.Entity<Payment>().Property(x => x.Amount).HasPrecision(18,2);
    }

    public IQueryable<T> All<T>() where T : class, IRecord => Set<T>().AsNoTracking();
    void IHospitalStore.Add<T>(T item) => Set<T>().Add(item);
    void IHospitalStore.Update<T>(T item) => Set<T>().Update(item);
    public async Task Commit(Func<Task> action)
    {
        await using var transaction = await Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await action();
        await SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
