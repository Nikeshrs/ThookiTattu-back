using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ThookiTattu.Domain;

public interface IRecord { int Id { get; set; } }

public class Patient : IRecord
{
    public int Id { get; set; }
    [Required, MaxLength(120)] public string Name { get; set; } = "";
    [Required, Phone, MaxLength(25)] public string Phone { get; set; } = "";
    public DateOnly BirthDate { get; set; }
    [Required, MaxLength(30)] public string Gender { get; set; } = "";
    [MaxLength(500)] public string? Address { get; set; }
}

public class Vital : IRecord
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public DateTime RecordedAt { get; set; }
    [Required, MaxLength(2000)] public string History { get; set; } = "";
    [Required, RegularExpression(@"\d{2,3}/\d{2,3}")] public string Pressure { get; set; } = "";
    [Range(1, 500)] public int Pulse { get; set; }
    [Range(1, 60)] public double Temperature { get; set; }
}

public class Department : IRecord
{
    public int Id { get; set; }
    [Required, MaxLength(100)] public string Name { get; set; } = "";
}

public class Doctor : IRecord
{
    public int Id { get; set; }
    public int DepartmentId { get; set; }
    [Required, MaxLength(120)] public string Name { get; set; } = "";
    [Required, MaxLength(120)] public string Specialty { get; set; } = "";
    [Required, Phone, MaxLength(25)] public string Phone { get; set; } = "";
}

public class Appointment : IRecord
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    public DateTime StartsAt { get; set; }
    [Required, MaxLength(500)] public string Reason { get; set; } = "";
    [Required, AllowedValues("Scheduled","Completed","Cancelled")] public string Status { get; set; } = "";
}

public class Consultation : IRecord
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    [Required, MaxLength(2000)] public string Diagnosis { get; set; } = "";
    [MaxLength(2000)] public string? Notes { get; set; }
}

public class Medicine : IRecord
{
    public int Id { get; set; }
    [Required, MaxLength(120)] public string Name { get; set; } = "";
    [Range(0,10000000)] public int Stock { get; set; }
    public DateOnly Expiry { get; set; }
}

public class Prescription : IRecord
{
    public int Id { get; set; }
    public int ConsultationId { get; set; }
    public int MedicineId { get; set; }
    [Required, MaxLength(500)] public string Instructions { get; set; } = "";
    [Range(1,100000)] public int Quantity { get; set; }
    public bool Dispensed { get; set; }
}

public class Bill : IRecord
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    [Required, MaxLength(500)] public string Description { get; set; } = "";
    [Range(0.01,100000000)] public decimal Amount { get; set; }
}

public class Payment : IRecord
{
    public int Id { get; set; }
    public int BillId { get; set; }
    [Range(0.01,100000000)] public decimal Amount { get; set; }
    [Required, AllowedValues("Cash","Card","Transfer","UPI")] public string Method { get; set; } = "";
    public DateTime PaidAt { get; set; }
}

public class Staff : IRecord
{
    public int Id { get; set; }
    [Required, MaxLength(120)] public string Name { get; set; } = "";
    [Required, EmailAddress, MaxLength(200)] public string Email { get; set; } = "";
    [Required, AllowedValues("Admin","Reception","Clinician","Pharmacy","Finance")] public string Role { get; set; } = "";
    public bool Active { get; set; } = true;
    [JsonIgnore] public string PasswordHash { get; set; } = "";
}
