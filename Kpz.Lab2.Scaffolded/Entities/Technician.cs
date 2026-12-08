using System;
using System.Collections.Generic;

namespace Kpz.Lab2.Scaffolded.Entities;

public partial class Technician
{
    public int Id { get; set; }

    public string FullName { get; set; } = null!;

    public string Phone { get; set; } = null!;

    public string Specialization { get; set; } = null!;

    public bool IsActive { get; set; }

    public virtual ICollection<ServiceRequest> ServiceRequests { get; set; } = new List<ServiceRequest>();
}
