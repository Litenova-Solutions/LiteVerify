using LiteVerify.Fixtures.Containers.Host;
using LiteVerify.Fixtures.PostgreSql;
using LiteVerify.Fixtures.PostgreSql.Host;
using LiteVerify.Generated;
using LiteVerify.Smoke.PostgreSql;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UsePostgreSql(
            new PostgresHostOptions
            {
                Mode = ContainerHostMode.Auto,
                UseTmpfs = true,
                UseFileCopyStrategy = true,
            },
            pg => pg
                .RegisterDatabaseFixture()
                .RegisterTemplate<BillingLedgerTemplate, BillingLedgerState>(
                    host => new BillingLedgerTemplate(host)));
});
