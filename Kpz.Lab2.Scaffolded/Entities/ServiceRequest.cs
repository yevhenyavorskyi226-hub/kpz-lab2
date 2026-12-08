using System;
using System.Collections.Generic;

namespace Kpz.Lab2.Scaffolded.Entities;

public partial class ServiceRequest
{
    public int Id { get; set; }

    public int ClientId { get; set; }

    public int AddressId { get; set; }

    public int? TechnicianId { get; set; }

    public string Description { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateOnly ScheduledDate { get; set; }

    public TimeOnly SlotStart { get; set; }

    public TimeOnly SlotEnd { get; set; }

    public string Status { get; set; } = null!;

    public decimal TotalAmount { get; set; }

    public byte[] Version { get; set; } = null!;

    public string Priority { get; set; } = null!;

    public virtual Address Address { get; set; } = null!;

    public virtual Client Client { get; set; } = null!;

    public virtual ICollection<RequestMaterial> RequestMaterials { get; set; } = new List<RequestMaterial>();

    public virtual Technician? Technician { get; set; }

    public virtual ICollection<WorkItem> WorkItems { get; set; } = new List<WorkItem>();
}
