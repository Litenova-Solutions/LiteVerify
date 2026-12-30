using LiteVerify.Fixtures.Sqlite;
using LiteVerify.Fixtures.Sqlite.Host;
using LiteVerify.Generated;
using LiteVerify.Smoke.Sqlite;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseSqlite(
            new SqliteTemplateOptions
            {
                StorageMode = SqliteStorageMode.AutoTmpfs,
                EnableWalOnClones = true,
            },
            sqlite => sqlite.RegisterTemplate<SqliteLedgerTemplate, SqliteLedgerState>(
                options => new SqliteLedgerTemplate(options)));
});
