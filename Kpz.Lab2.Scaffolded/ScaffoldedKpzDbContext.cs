using System;
using System.Collections.Generic;
using Kpz.Lab2.Scaffolded.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kpz.Lab2.Scaffolded;

public partial class ScaffoldedKpzDbContext : DbContext
{
    public ScaffoldedKpzDbContext(DbContextOptions<ScaffoldedKpzDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Address> Addresses { get; set; }

    public virtual DbSet<Client> Clients { get; set; }

    public virtual DbSet<Material> Materials { get; set; }

    public virtual DbSet<RequestMaterial> RequestMaterials { get; set; }

    public virtual DbSet<ServiceRequest> ServiceRequests { get; set; }

    public virtual DbSet<Technician> Technicians { get; set; }

    public virtual DbSet<WorkItem> WorkItems { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Address>(entity =>
        {
            entity.HasIndex(e => e.ClientId, "IX_Addresses_ClientId");

            entity.Property(e => e.Apartment).HasMaxLength(20);
            entity.Property(e => e.Building).HasMaxLength(20);
            entity.Property(e => e.City).HasMaxLength(100);
            entity.Property(e => e.Street).HasMaxLength(150);

            entity.HasOne(d => d.Client).WithMany(p => p.Addresses).HasForeignKey(d => d.ClientId);
        });

        modelBuilder.Entity<Client>(entity =>
        {
            entity.HasIndex(e => e.Phone, "IX_Clients_Phone").IsUnique();

            entity.Property(e => e.Email).HasMaxLength(256);
            entity.Property(e => e.FullName).HasMaxLength(150);
            entity.Property(e => e.Phone).HasMaxLength(20);
        });

        modelBuilder.Entity<Material>(entity =>
        {
            entity.HasIndex(e => e.Code, "IX_Materials_Code").IsUnique();

            entity.Property(e => e.Code).HasMaxLength(20);
            entity.Property(e => e.Name).HasMaxLength(150);
            entity.Property(e => e.Unit).HasMaxLength(10);
            entity.Property(e => e.UnitPrice).HasColumnType("decimal(18, 2)");
        });

        modelBuilder.Entity<RequestMaterial>(entity =>
        {
            entity.HasKey(e => new { e.RequestId, e.MaterialId });

            entity.HasIndex(e => e.MaterialId, "IX_RequestMaterials_MaterialId");

            entity.Property(e => e.UnitPrice).HasColumnType("decimal(18, 2)");

            entity.HasOne(d => d.Material).WithMany(p => p.RequestMaterials)
                .HasForeignKey(d => d.MaterialId)
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(d => d.Request).WithMany(p => p.RequestMaterials).HasForeignKey(d => d.RequestId);
        });

        modelBuilder.Entity<ServiceRequest>(entity =>
        {
            entity.HasIndex(e => e.AddressId, "IX_ServiceRequests_AddressId");

            entity.HasIndex(e => e.ClientId, "IX_ServiceRequests_ClientId");

            entity.HasIndex(e => new { e.Status, e.Priority }, "IX_ServiceRequests_Status_Priority");

            entity.HasIndex(e => new { e.Status, e.ScheduledDate }, "IX_ServiceRequests_Status_ScheduledDate");

            entity.HasIndex(e => e.TechnicianId, "IX_ServiceRequests_TechnicianId");

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysutcdatetime())");
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.Priority)
                .HasMaxLength(10)
                .HasDefaultValue("Normal");
            entity.Property(e => e.Status).HasMaxLength(20);
            entity.Property(e => e.TotalAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Version)
                .IsRowVersion()
                .IsConcurrencyToken();

            entity.HasOne(d => d.Address).WithMany(p => p.ServiceRequests)
                .HasForeignKey(d => d.AddressId)
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(d => d.Client).WithMany(p => p.ServiceRequests)
                .HasForeignKey(d => d.ClientId)
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(d => d.Technician).WithMany(p => p.ServiceRequests)
                .HasForeignKey(d => d.TechnicianId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Technician>(entity =>
        {
            entity.HasIndex(e => e.Phone, "IX_Technicians_Phone").IsUnique();

            entity.Property(e => e.FullName).HasMaxLength(150);
            entity.Property(e => e.Phone).HasMaxLength(20);
            entity.Property(e => e.Specialization).HasMaxLength(100);
        });

        modelBuilder.Entity<WorkItem>(entity =>
        {
            entity.HasIndex(e => e.RequestId, "IX_WorkItems_RequestId");

            entity.Property(e => e.Description).HasMaxLength(300);
            entity.Property(e => e.Price).HasColumnType("decimal(18, 2)");

            entity.HasOne(d => d.Request).WithMany(p => p.WorkItems).HasForeignKey(d => d.RequestId);
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
