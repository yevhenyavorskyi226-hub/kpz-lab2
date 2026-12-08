using System;
using System.Collections.Generic;

namespace Kpz.Lab2.Scaffolded.Entities;

public partial class Material
{
    public int Id { get; set; }

    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string Unit { get; set; } = null!;

    public decimal UnitPrice { get; set; }

    public int StockQuantity { get; set; }

    public virtual ICollection<RequestMaterial> RequestMaterials { get; set; } = new List<RequestMaterial>();
}
