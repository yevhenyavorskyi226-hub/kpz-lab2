BEGIN TRANSACTION;
ALTER TABLE [ServiceRequests] ADD [Priority] nvarchar(10) NOT NULL DEFAULT N'Normal';

CREATE INDEX [IX_ServiceRequests_Status_Priority] ON [ServiceRequests] ([Status], [Priority]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261207222541_AddRequestPriority', N'10.0.15');

COMMIT;
GO

