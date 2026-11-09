SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.FarmTasks', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.FarmTasks
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FarmTasks PRIMARY KEY,
            FarmId int NOT NULL,
            Title nvarchar(max) NOT NULL,
            Link nvarchar(max) NOT NULL,
            Assignee nvarchar(max) NOT NULL,
            Priority nvarchar(max) NOT NULL,
            Deadline datetime2 NOT NULL,
            Status nvarchar(max) NOT NULL,
            CreatedAt datetime2 NOT NULL,
            CompletedAt datetime2 NULL,
            CONSTRAINT FK_FarmTasks_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_FarmTasks_FarmId ON dbo.FarmTasks(FarmId);
    END;

    IF OBJECT_ID(N'dbo.FieldReports', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.FieldReports
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FieldReports PRIMARY KEY,
            ShiftId int NOT NULL,
            Category nvarchar(50) NOT NULL,
            Summary nvarchar(2000) NOT NULL,
            Status nvarchar(30) NOT NULL,
            CreatedUtc datetime2 NOT NULL,
            Recommendation nvarchar(2000) NULL,
            RecommendedByUserId int NULL,
            RecommendedUtc datetime2 NULL,
            ApprovedByUserId int NULL,
            ApprovedUtc datetime2 NULL,
            CONSTRAINT FK_FieldReports_Shifts_ShiftId FOREIGN KEY (ShiftId) REFERENCES dbo.Shifts(Id) ON DELETE NO ACTION,
            CONSTRAINT FK_FieldReports_Users_ApprovedByUserId FOREIGN KEY (ApprovedByUserId) REFERENCES dbo.Users(Id) ON DELETE NO ACTION,
            CONSTRAINT FK_FieldReports_Users_RecommendedByUserId FOREIGN KEY (RecommendedByUserId) REFERENCES dbo.Users(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_FieldReports_ApprovedByUserId ON dbo.FieldReports(ApprovedByUserId);
        CREATE INDEX IX_FieldReports_RecommendedByUserId ON dbo.FieldReports(RecommendedByUserId);
        CREATE INDEX IX_FieldReports_ShiftId ON dbo.FieldReports(ShiftId);
        CREATE INDEX IX_FieldReports_Status ON dbo.FieldReports(Status);
    END;

    IF OBJECT_ID(N'dbo.InventoryUsages', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.InventoryUsages
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_InventoryUsages PRIMARY KEY,
            FarmId int NOT NULL,
            Item nvarchar(max) NOT NULL,
            Quantity decimal(18,2) NOT NULL,
            Unit nvarchar(max) NOT NULL,
            UsedFor nvarchar(max) NOT NULL,
            Who nvarchar(max) NOT NULL,
            CreatedAt datetime2 NOT NULL,
            CONSTRAINT FK_InventoryUsages_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_InventoryUsages_FarmId ON dbo.InventoryUsages(FarmId);
    END;

    IF OBJECT_ID(N'dbo.LivestockBatches', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.LivestockBatches
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LivestockBatches PRIMARY KEY,
            FarmId int NOT NULL,
            Name nvarchar(max) NOT NULL,
            Size nvarchar(max) NOT NULL,
            Purpose nvarchar(max) NOT NULL,
            Stage nvarchar(max) NOT NULL,
            Status nvarchar(max) NOT NULL,
            CONSTRAINT FK_LivestockBatches_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_LivestockBatches_FarmId ON dbo.LivestockBatches(FarmId);
    END;

    IF OBJECT_ID(N'dbo.LivestockBreedings', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.LivestockBreedings
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LivestockBreedings PRIMARY KEY,
            FarmId int NOT NULL,
            Batch nvarchar(max) NOT NULL,
            Event nvarchar(max) NOT NULL,
            Date datetime2 NOT NULL,
            Notes nvarchar(max) NOT NULL,
            CONSTRAINT FK_LivestockBreedings_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_LivestockBreedings_FarmId ON dbo.LivestockBreedings(FarmId);
    END;

    IF OBJECT_ID(N'dbo.LivestockHealthRecords', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.LivestockHealthRecords
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LivestockHealthRecords PRIMARY KEY,
            FarmId int NOT NULL,
            Batch nvarchar(max) NOT NULL,
            Text nvarchar(max) NOT NULL,
            Who nvarchar(max) NOT NULL,
            CreatedAt datetime2 NOT NULL,
            CONSTRAINT FK_LivestockHealthRecords_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_LivestockHealthRecords_FarmId ON dbo.LivestockHealthRecords(FarmId);
    END;

    IF OBJECT_ID(N'dbo.LivestockLogs', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.LivestockLogs
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LivestockLogs PRIMARY KEY,
            FarmId int NOT NULL,
            Type nvarchar(max) NOT NULL,
            Text nvarchar(max) NOT NULL,
            Who nvarchar(max) NOT NULL,
            CreatedAt datetime2 NOT NULL,
            CONSTRAINT FK_LivestockLogs_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_LivestockLogs_FarmId ON dbo.LivestockLogs(FarmId);
    END;

    IF OBJECT_ID(N'dbo.LivestockProductions', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.LivestockProductions
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LivestockProductions PRIMARY KEY,
            FarmId int NOT NULL,
            Batch nvarchar(max) NOT NULL,
            Metric nvarchar(max) NOT NULL,
            Value nvarchar(max) NOT NULL,
            Date datetime2 NOT NULL,
            CONSTRAINT FK_LivestockProductions_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_LivestockProductions_FarmId ON dbo.LivestockProductions(FarmId);
    END;

    IF OBJECT_ID(N'dbo.LivestockVaccinations', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.LivestockVaccinations
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LivestockVaccinations PRIMARY KEY,
            FarmId int NOT NULL,
            Batch nvarchar(max) NOT NULL,
            Vaccine nvarchar(max) NOT NULL,
            Due datetime2 NOT NULL,
            Status nvarchar(max) NOT NULL,
            CONSTRAINT FK_LivestockVaccinations_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_LivestockVaccinations_FarmId ON dbo.LivestockVaccinations(FarmId);
    END;

    IF OBJECT_ID(N'dbo.OperatingCosts', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.OperatingCosts
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OperatingCosts PRIMARY KEY,
            FarmId int NOT NULL,
            Date datetime2 NOT NULL,
            Category nvarchar(max) NOT NULL,
            Description nvarchar(max) NOT NULL,
            Amount decimal(18,2) NOT NULL,
            CONSTRAINT FK_OperatingCosts_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_OperatingCosts_FarmId ON dbo.OperatingCosts(FarmId);
    END;

    IF OBJECT_ID(N'dbo.PurchaseLogs', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.PurchaseLogs
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PurchaseLogs PRIMARY KEY,
            FarmId int NOT NULL,
            Type nvarchar(max) NOT NULL,
            Text nvarchar(max) NOT NULL,
            Who nvarchar(max) NOT NULL,
            Status nvarchar(max) NOT NULL,
            CreatedAt datetime2 NOT NULL,
            CONSTRAINT FK_PurchaseLogs_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_PurchaseLogs_FarmId ON dbo.PurchaseLogs(FarmId);
    END;

    IF OBJECT_ID(N'dbo.TaskHistories', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.TaskHistories
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TaskHistories PRIMARY KEY,
            FarmId int NOT NULL,
            FarmTaskId int NOT NULL,
            Action nvarchar(max) NOT NULL,
            Status nvarchar(max) NOT NULL,
            ChangedBy nvarchar(max) NOT NULL,
            CreatedAt datetime2 NOT NULL,
            CONSTRAINT FK_TaskHistories_FarmTasks_FarmTaskId FOREIGN KEY (FarmTaskId) REFERENCES dbo.FarmTasks(Id) ON DELETE CASCADE,
            CONSTRAINT FK_TaskHistories_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_TaskHistories_FarmId ON dbo.TaskHistories(FarmId);
        CREATE INDEX IX_TaskHistories_FarmTaskId ON dbo.TaskHistories(FarmTaskId);
    END;

    IF COL_LENGTH(N'dbo.InventoryItems', N'Reorder') IS NULL
    BEGIN
        ALTER TABLE dbo.InventoryItems
            ADD Reorder decimal(18,2) NOT NULL
                CONSTRAINT DF_InventoryItems_Reorder_Repair DEFAULT (0) WITH VALUES;

        IF COL_LENGTH(N'dbo.InventoryItems', N'ReorderLevel') IS NOT NULL
            EXEC(N'UPDATE dbo.InventoryItems SET Reorder = ReorderLevel;');
    END;

    IF COL_LENGTH(N'dbo.InventoryItems', N'ReorderLevel') IS NOT NULL
       AND NOT EXISTS
       (
           SELECT 1 FROM sys.default_constraints d
           JOIN sys.columns c ON c.object_id=d.parent_object_id AND c.column_id=d.parent_column_id
           WHERE d.parent_object_id=OBJECT_ID(N'dbo.InventoryItems') AND c.name=N'ReorderLevel'
       )
        EXEC(N'ALTER TABLE dbo.InventoryItems ADD CONSTRAINT DF_InventoryItems_ReorderLevel_Repair DEFAULT (0) FOR ReorderLevel;');

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.InventoryItems') AND name = N'IX_InventoryItems_FarmId')
        CREATE INDEX IX_InventoryItems_FarmId ON dbo.InventoryItems(FarmId);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Suppliers') AND name = N'IX_Suppliers_FarmId')
        CREATE INDEX IX_Suppliers_FarmId ON dbo.Suppliers(FarmId);

    IF COL_LENGTH(N'dbo.CropPlantings', N'InitialCount') IS NULL
        ALTER TABLE dbo.CropPlantings ADD InitialCount int NULL;
    IF COL_LENGTH(N'dbo.CropPlantings', N'CurrentCount') IS NULL
        ALTER TABLE dbo.CropPlantings ADD CurrentCount int NULL;
    IF COL_LENGTH(N'dbo.CropPlantings', N'LifecycleStatus') IS NULL
        ALTER TABLE dbo.CropPlantings ADD LifecycleStatus nvarchar(max) NOT NULL CONSTRAINT DF_CropPlantings_LifecycleStatus_Repair DEFAULT (N'Active') WITH VALUES;
    EXEC(N'UPDATE dbo.CropPlantings SET LifecycleStatus=N''Active'' WHERE LifecycleStatus IS NULL OR LifecycleStatus=N'''';');

    IF COL_LENGTH(N'dbo.LivestockBatches', N'InitialCount') IS NULL
        ALTER TABLE dbo.LivestockBatches ADD InitialCount int NULL;
    IF COL_LENGTH(N'dbo.LivestockBatches', N'CurrentCount') IS NULL
        ALTER TABLE dbo.LivestockBatches ADD CurrentCount int NULL;
    IF COL_LENGTH(N'dbo.LivestockBatches', N'LifecycleStatus') IS NULL
        ALTER TABLE dbo.LivestockBatches ADD LifecycleStatus nvarchar(max) NOT NULL CONSTRAINT DF_LivestockBatches_LifecycleStatus_Repair DEFAULT (N'Active') WITH VALUES;
    EXEC(N'UPDATE dbo.LivestockBatches SET LifecycleStatus=N''Active'' WHERE LifecycleStatus IS NULL OR LifecycleStatus=N'''';');

    IF OBJECT_ID(N'dbo.FarmOperationTransactions', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.FarmOperationTransactions
        (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FarmOperationTransactions PRIMARY KEY,
            FarmId int NOT NULL,
            Module nvarchar(max) NOT NULL,
            Action nvarchar(max) NOT NULL,
            RelatedRecordType nvarchar(450) NULL,
            RelatedRecordId int NULL,
            InventoryItemId int NULL,
            Quantity decimal(18,2) NOT NULL,
            Unit nvarchar(max) NOT NULL,
            OccurredAt datetime2 NOT NULL,
            Reason nvarchar(max) NULL,
            Destination nvarchar(max) NULL,
            PerformedBy nvarchar(max) NOT NULL,
            Notes nvarchar(max) NULL,
            CreatedAt datetime2 NOT NULL,
            CONSTRAINT FK_FarmOperationTransactions_Farms_FarmId FOREIGN KEY (FarmId) REFERENCES dbo.Farms(Id) ON DELETE NO ACTION,
            CONSTRAINT FK_FarmOperationTransactions_InventoryItems_InventoryItemId FOREIGN KEY (InventoryItemId) REFERENCES dbo.InventoryItems(Id) ON DELETE NO ACTION
        );
        CREATE INDEX IX_FarmOperationTransactions_FarmId_OccurredAt ON dbo.FarmOperationTransactions(FarmId,OccurredAt);
        CREATE INDEX IX_FarmOperationTransactions_InventoryItemId ON dbo.FarmOperationTransactions(InventoryItemId);
        CREATE INDEX IX_FarmOperationTransactions_RelatedRecordType_RelatedRecordId ON dbo.FarmOperationTransactions(RelatedRecordType,RelatedRecordId);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;

SELECT t.name AS TableName
FROM sys.tables t
WHERE t.name IN
(
    N'FarmTasks',N'FieldReports',N'InventoryUsages',N'LivestockBatches',
    N'LivestockBreedings',N'LivestockHealthRecords',N'LivestockLogs',
    N'LivestockProductions',N'LivestockVaccinations',N'OperatingCosts',
    N'PurchaseLogs',N'TaskHistories',N'FarmOperationTransactions'
)
ORDER BY t.name;

SELECT c.name AS InventoryColumn
FROM sys.columns c
WHERE c.object_id = OBJECT_ID(N'dbo.InventoryItems')
  AND c.name IN (N'Reorder',N'ReorderLevel')
ORDER BY c.name;