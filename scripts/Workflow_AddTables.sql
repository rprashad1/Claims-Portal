-- SQL script to create workflow engine tables (SQL Server)
-- Run this against your ClaimsPortal database to add the new tables

CREATE TABLE WorkflowTemplates (
    TemplateId BIGINT IDENTITY(1,1) PRIMARY KEY,
    Name NVARCHAR(200) NOT NULL,
    ClaimType NVARCHAR(50) NOT NULL,
    Description NVARCHAR(MAX) NULL,
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedBy NVARCHAR(100) NULL,
    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE WorkflowVersions (
    VersionId BIGINT IDENTITY(1,1) PRIMARY KEY,
    TemplateId BIGINT NOT NULL,
    VersionNumber INT NOT NULL,
    Notes NVARCHAR(MAX) NULL,
    EffectiveDate DATETIME2 NULL,
    IsActive BIT NOT NULL DEFAULT 1,
    CONSTRAINT FK_WorkflowVersions_Template FOREIGN KEY (TemplateId) REFERENCES WorkflowTemplates(TemplateId)
);

CREATE TABLE WorkflowSteps (
    StepId BIGINT IDENTITY(1,1) PRIMARY KEY,
    VersionId BIGINT NOT NULL,
    StepKey NVARCHAR(100) NULL,
    Name NVARCHAR(200) NOT NULL,
    StepOrder INT NOT NULL,
    ResponsibleRole NVARCHAR(100) NULL,
    Required BIT NOT NULL DEFAULT 1,
    AutoComplete BIT NOT NULL DEFAULT 0,
    SlaDays INT NULL,
    BlockClosure BIT NOT NULL DEFAULT 1,
    StatusTrigger NVARCHAR(100) NULL,
    CONSTRAINT FK_WorkflowSteps_Version FOREIGN KEY (VersionId) REFERENCES WorkflowVersions(VersionId)
);

CREATE TABLE WorkflowInstances (
    InstanceId BIGINT IDENTITY(1,1) PRIMARY KEY,
    VersionId BIGINT NOT NULL,
    ClaimNumber NVARCHAR(100) NOT NULL,
    SubClaimId BIGINT NULL,
    Status NVARCHAR(50) NOT NULL,
    StartedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    CompletedAt DATETIME2 NULL,
    CONSTRAINT FK_WorkflowInstances_Version FOREIGN KEY (VersionId) REFERENCES WorkflowVersions(VersionId)
);

CREATE TABLE WorkflowStepInstances (
    StepInstanceId BIGINT IDENTITY(1,1) PRIMARY KEY,
    InstanceId BIGINT NOT NULL,
    StepId BIGINT NOT NULL,
    State NVARCHAR(50) NOT NULL,
    AssignedTo NVARCHAR(200) NULL,
    StartedAt DATETIME2 NULL,
    CompletedAt DATETIME2 NULL,
    DueAt DATETIME2 NULL,
    CONSTRAINT FK_WorkflowStepInstances_Instance FOREIGN KEY (InstanceId) REFERENCES WorkflowInstances(InstanceId),
    CONSTRAINT FK_WorkflowStepInstances_Step FOREIGN KEY (StepId) REFERENCES WorkflowSteps(StepId)
);

CREATE TABLE CoverageDecisions (
    CoverageDecisionId BIGINT IDENTITY(1,1) PRIMARY KEY,
    InstanceId BIGINT NOT NULL,
    Decision NVARCHAR(50) NOT NULL,
    Reason NVARCHAR(MAX) NULL,
    PerformedBy NVARCHAR(200) NOT NULL,
    PerformedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_CoverageDecisions_Instance FOREIGN KEY (InstanceId) REFERENCES WorkflowInstances(InstanceId)
);

CREATE TABLE WorkflowAudits (
    AuditId BIGINT IDENTITY(1,1) PRIMARY KEY,
    UserId NVARCHAR(200) NOT NULL,
    Timestamp DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    Action NVARCHAR(200) NOT NULL,
    OldValue NVARCHAR(MAX) NULL,
    NewValue NVARCHAR(MAX) NULL,
    Reason NVARCHAR(MAX) NULL
);

GO

-- Indexes to help dashboard queries
CREATE INDEX IX_WorkflowInstances_Status ON WorkflowInstances(Status);
CREATE INDEX IX_WorkflowStepInstances_State ON WorkflowStepInstances(State);
CREATE INDEX IX_WorkflowSteps_VersionId ON WorkflowSteps(VersionId);
