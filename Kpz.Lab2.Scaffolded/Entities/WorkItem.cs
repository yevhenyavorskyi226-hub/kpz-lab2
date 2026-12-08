using System;
using System.Collections.Generic;

namespace Kpz.Lab2.Scaffolded.Entities;

public partial class WorkItem
{
    public int Id { get; set; }

    public int RequestId { get; set; }

    public string Description { get; set; } = null!;

    public decimal Price { get; set; }

    public virtual ServiceRequest Request { get; set; } = null!;
}
