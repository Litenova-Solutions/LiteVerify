using LiteVerify.Bench.HeavyPostgres;
using LiteVerify.Fixtures.Containers.Host;
using LiteVerify.Fixtures.PostgreSql;
using LiteVerify.Fixtures.PostgreSql.Host;
using LiteVerify.Generated;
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
                MaxConnections = 1000,
                SharedBuffers = "512MB",
            },
            pg => pg.RegisterTemplate<HeavySchemaTemplate, HeavySchemaState>(
                host => new HeavySchemaTemplate(host)));
});
