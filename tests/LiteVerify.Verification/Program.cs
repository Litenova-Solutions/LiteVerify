using LiteVerify.Generated;
using LiteVerify.TestingPlatform;
using LiteVerify.Verification.Support;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .RegisterFixture<FirstLeaseFixture, string>(() => new FirstLeaseFixture())
        .RegisterFixture<SecondLeaseFixture, int>(() => new SecondLeaseFixture())
        .RegisterFixture<UnavailableProbeFixture, string>(() => new UnavailableProbeFixture())
        .RegisterFixture<SampleGitRepoTemplate, SampleGitRepoState>(() => new SampleGitRepoTemplate());
});
