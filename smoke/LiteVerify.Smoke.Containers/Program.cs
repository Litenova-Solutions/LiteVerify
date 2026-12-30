using LiteVerify.Fixtures.Kafka;
using LiteVerify.Fixtures.MySql;
using LiteVerify.Fixtures.RabbitMq;
using LiteVerify.Fixtures.SqlServer;
using LiteVerify.Generated;
using LiteVerify.Smoke.Containers;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseSqlServer(
            null,
            sql => sql
                .RegisterDatabaseFixture()
                .RegisterTemplate<SqlLedgerTemplate, SqlLedgerState>(s => new SqlLedgerTemplate(s)))
        .UseMySql(
            null,
            mysql => mysql
                .RegisterDatabaseFixture()
                .RegisterTemplate<MySqlLedgerTemplate, MySqlLedgerState>(s => new MySqlLedgerTemplate(s)))
        .UseRabbitMq()
        .UseKafka();
});
