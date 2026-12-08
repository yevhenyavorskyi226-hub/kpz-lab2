namespace Kpz.Lab2.Data.Entities;

/// <summary>Майстер виїзного сервісу.</summary>
public sealed class Technician
{
    public int Id { get; set; }
    public required string FullName { get; set; }
    public required string Phone { get; set; }
    public required string Specialization { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<ServiceRequest> Requests { get; set; } = [];
}
