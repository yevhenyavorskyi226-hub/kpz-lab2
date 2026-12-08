IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
CREATE TABLE [Clients] (
    [Id] int NOT NULL IDENTITY,
    [FullName] nvarchar(150) NOT NULL,
    [Phone] nvarchar(20) NOT NULL,
    [Email] nvarchar(256) NULL,
    CONSTRAINT [PK_Clients] PRIMARY KEY ([Id])
);

CREATE TABLE [Materials] (
    [Id] int NOT NULL IDENTITY,
    [Code] nvarchar(20) NOT NULL,
    [Name] nvarchar(150) NOT NULL,
    [Unit] nvarchar(10) NOT NULL,
    [UnitPrice] decimal(18,2) NOT NULL,
    [StockQuantity] int NOT NULL,
    CONSTRAINT [PK_Materials] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Materials_StockQuantity] CHECK ([StockQuantity] >= 0),
    CONSTRAINT [CK_Materials_UnitPrice] CHECK ([UnitPrice] >= 0)
);

CREATE TABLE [Technicians] (
    [Id] int NOT NULL IDENTITY,
    [FullName] nvarchar(150) NOT NULL,
    [Phone] nvarchar(20) NOT NULL,
    [Specialization] nvarchar(100) NOT NULL,
    [IsActive] bit NOT NULL,
    CONSTRAINT [PK_Technicians] PRIMARY KEY ([Id])
);

CREATE TABLE [Addresses] (
    [Id] int NOT NULL IDENTITY,
    [ClientId] int NOT NULL,
    [City] nvarchar(100) NOT NULL,
    [Street] nvarchar(150) NOT NULL,
    [Building] nvarchar(20) NOT NULL,
    [Apartment] nvarchar(20) NULL,
    CONSTRAINT [PK_Addresses] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Addresses_Clients_ClientId] FOREIGN KEY ([ClientId]) REFERENCES [Clients] ([Id]) ON DELETE CASCADE
);

CREATE TABLE [ServiceRequests] (
    [Id] int NOT NULL IDENTITY,
    [ClientId] int NOT NULL,
    [AddressId] int NOT NULL,
    [TechnicianId] int NULL,
    [Description] nvarchar(1000) NOT NULL,
    [CreatedAt] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
    [ScheduledDate] date NOT NULL,
    [SlotStart] time NOT NULL,
    [SlotEnd] time NOT NULL,
    [Status] nvarchar(20) NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [Version] rowversion NOT NULL,
    CONSTRAINT [PK_ServiceRequests] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_ServiceRequests_Slot] CHECK ([SlotEnd] > [SlotStart]),
    CONSTRAINT [CK_ServiceRequests_TotalAmount] CHECK ([TotalAmount] >= 0),
    CONSTRAINT [FK_ServiceRequests_Addresses_AddressId] FOREIGN KEY ([AddressId]) REFERENCES [Addresses] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_ServiceRequests_Clients_ClientId] FOREIGN KEY ([ClientId]) REFERENCES [Clients] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_ServiceRequests_Technicians_TechnicianId] FOREIGN KEY ([TechnicianId]) REFERENCES [Technicians] ([Id]) ON DELETE SET NULL
);

CREATE TABLE [RequestMaterials] (
    [RequestId] int NOT NULL,
    [MaterialId] int NOT NULL,
    [Quantity] int NOT NULL,
    [UnitPrice] decimal(18,2) NOT NULL,
    CONSTRAINT [PK_RequestMaterials] PRIMARY KEY ([RequestId], [MaterialId]),
    CONSTRAINT [CK_RequestMaterials_Quantity] CHECK ([Quantity] > 0),
    CONSTRAINT [FK_RequestMaterials_Materials_MaterialId] FOREIGN KEY ([MaterialId]) REFERENCES [Materials] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_RequestMaterials_ServiceRequests_RequestId] FOREIGN KEY ([RequestId]) REFERENCES [ServiceRequests] ([Id]) ON DELETE CASCADE
);

CREATE TABLE [WorkItems] (
    [Id] int NOT NULL IDENTITY,
    [RequestId] int NOT NULL,
    [Description] nvarchar(300) NOT NULL,
    [Price] decimal(18,2) NOT NULL,
    CONSTRAINT [PK_WorkItems] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_WorkItems_Price] CHECK ([Price] >= 0),
    CONSTRAINT [FK_WorkItems_ServiceRequests_RequestId] FOREIGN KEY ([RequestId]) REFERENCES [ServiceRequests] ([Id]) ON DELETE CASCADE
);

IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Code', N'Name', N'StockQuantity', N'Unit', N'UnitPrice') AND [object_id] = OBJECT_ID(N'[Materials]'))
    SET IDENTITY_INSERT [Materials] ON;
INSERT INTO [Materials] ([Id], [Code], [Name], [StockQuantity], [Unit], [UnitPrice])
VALUES (1, N'PIPE-20', N'Труба PPR 20 мм', 200, N'м', 45.0),
(2, N'FIT-20', N'Фітинг PPR 20 мм', 300, N'шт', 18.5),
(3, N'CAB-25', N'Кабель ВВГ 3x2.5', 500, N'м', 52.0),
(4, N'SOCK-01', N'Розетка подвійна', 60, N'шт', 145.0),
(5, N'FREON-410', N'Фреон R410A', 40, N'кг', 650.0),
(6, N'SEAL-01', N'Герметик силіконовий', 80, N'шт', 120.0),
(7, N'HEAT-2K', N'ТЕН 2 кВт', 15, N'шт', 890.0),
(8, N'BRK-16', N'Автомат 16 А', 50, N'шт', 210.0);
IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Code', N'Name', N'StockQuantity', N'Unit', N'UnitPrice') AND [object_id] = OBJECT_ID(N'[Materials]'))
    SET IDENTITY_INSERT [Materials] OFF;

IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'FullName', N'IsActive', N'Phone', N'Specialization') AND [object_id] = OBJECT_ID(N'[Technicians]'))
    SET IDENTITY_INSERT [Technicians] ON;
INSERT INTO [Technicians] ([Id], [FullName], [IsActive], [Phone], [Specialization])
VALUES (1, N'Олег Ковальчук', CAST(1 AS bit), N'+380671112201', N'Сантехніка'),
(2, N'Ігор Мельник', CAST(1 AS bit), N'+380671112202', N'Електрика'),
(3, N'Андрій Бойко', CAST(1 AS bit), N'+380671112203', N'Кондиціонери'),
(4, N'Василь Ткачук', CAST(1 AS bit), N'+380671112204', N'Побутова техніка');
IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'FullName', N'IsActive', N'Phone', N'Specialization') AND [object_id] = OBJECT_ID(N'[Technicians]'))
    SET IDENTITY_INSERT [Technicians] OFF;

CREATE INDEX [IX_Addresses_ClientId] ON [Addresses] ([ClientId]);

CREATE UNIQUE INDEX [IX_Clients_Phone] ON [Clients] ([Phone]);

CREATE UNIQUE INDEX [IX_Materials_Code] ON [Materials] ([Code]);

CREATE INDEX [IX_RequestMaterials_MaterialId] ON [RequestMaterials] ([MaterialId]);

CREATE INDEX [IX_ServiceRequests_AddressId] ON [ServiceRequests] ([AddressId]);

CREATE INDEX [IX_ServiceRequests_ClientId] ON [ServiceRequests] ([ClientId]);

CREATE INDEX [IX_ServiceRequests_Status_ScheduledDate] ON [ServiceRequests] ([Status], [ScheduledDate]);

CREATE INDEX [IX_ServiceRequests_TechnicianId] ON [ServiceRequests] ([TechnicianId]);

CREATE UNIQUE INDEX [IX_Technicians_Phone] ON [Technicians] ([Phone]);

CREATE INDEX [IX_WorkItems_RequestId] ON [WorkItems] ([RequestId]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261207221409_InitialCreate', N'10.0.15');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [ServiceRequests] ADD [Priority] nvarchar(10) NOT NULL DEFAULT N'Normal';

CREATE INDEX [IX_ServiceRequests_Status_Priority] ON [ServiceRequests] ([Status], [Priority]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261207222541_AddRequestPriority', N'10.0.15');

COMMIT;
GO

