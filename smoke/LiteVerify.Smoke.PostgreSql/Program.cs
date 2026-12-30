using LiteVerify.Generated;
using LiteVerify.Fixtures.PostgreSql;
using LiteVerify.Fixtures.PostgreSql.Host;
using LiteVerify.Smoke.PostgreSql;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UsePostgreSql(
            new PostgresHostOptions
            {
                Mode = PostgresHostMode.Auto,
                UseTmpfs = true,
                UseFileCopyStrategy = true,
            },
            pg => pg
                .RegisterDatabaseFixture()
                .RegisterTemplate<BillingLedgerTemplate, BillingLedgerState>(
                    server => new BillingLedgerTemplate(server)));
});
