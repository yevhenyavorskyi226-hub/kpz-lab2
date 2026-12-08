using System;
using System.Collections.Generic;

namespace Kpz.Lab2.Scaffolded.Entities;

public partial class RequestMaterial
{
    public int RequestId { get; set; }

    public int MaterialId { get; set; }

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public virtual Material Material { get; set; } = null!;

    public virtual ServiceRequest Request { get; set; } = null!;
}
