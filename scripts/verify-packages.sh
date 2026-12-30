#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUTPUT_DIR="${ROOT_DIR}/artifacts/packages"
VERSION=""
SKIP_BUILD=false
SKIP_CONSUMER=false

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version)
      VERSION="$2"
      shift 2
      ;;
    --output)
      OUTPUT_DIR="$2"
      shift 2
      ;;
    --skip-build)
      SKIP_BUILD=true
      shift
      ;;
    --skip-consumer)
      SKIP_CONSUMER=true
      shift
      ;;
    *)
      echo "Unknown option: $1" >&2
      exit 1
      ;;
  esac
done

if [[ "${OUTPUT_DIR}" != /* ]]; then
  OUTPUT_DIR="${ROOT_DIR}/${OUTPUT_DIR}"
fi

if [[ -z "${VERSION}" ]]; then
  VERSION="$(sed -n 's|.*<VersionPrefix>\([^<]*\)</VersionPrefix>.*|\1|p' "${ROOT_DIR}/src/Directory.Build.props" | head -n 1 | tr -d '[:space:]')"
fi

if [[ -z "${VERSION}" ]]; then
  echo "Failed to resolve package version." >&2
  exit 1
fi

PROJECTS=(
  "src/LiteVerify.Abstractions/LiteVerify.Abstractions.csproj"
  "src/LiteVerify/LiteVerify.csproj"
  "src/LiteVerify.SourceGen/LiteVerify.SourceGen.csproj"
  "src/LiteVerify.TestingPlatform/LiteVerify.TestingPlatform.csproj"
  "src/LiteVerify.Extensions.Microsoft.DependencyInjection/LiteVerify.Extensions.Microsoft.DependencyInjection.csproj"
  "src/LiteVerify.Fixtures.Containers/LiteVerify.Fixtures.Containers.csproj"
  "src/LiteVerify.Fixtures.Kafka/LiteVerify.Fixtures.Kafka.csproj"
  "src/LiteVerify.Fixtures.MySql/LiteVerify.Fixtures.MySql.csproj"
  "src/LiteVerify.Fixtures.PostgreSql/LiteVerify.Fixtures.PostgreSql.csproj"
  "src/LiteVerify.Fixtures.RabbitMq/LiteVerify.Fixtures.RabbitMq.csproj"
  "src/LiteVerify.Fixtures.Roslyn/LiteVerify.Fixtures.Roslyn.csproj"
  "src/LiteVerify.Fixtures.Sqlite/LiteVerify.Fixtures.Sqlite.csproj"
  "src/LiteVerify.Fixtures.SqlServer/LiteVerify.Fixtures.SqlServer.csproj"
  "src/LiteVerify.Fixtures.Workspace/LiteVerify.Fixtures.Workspace.csproj"
  "src/LiteVerify.Snapshots/LiteVerify.Snapshots.csproj"
  "src/LiteVerify.Theorems.Z3/LiteVerify.Theorems.Z3.csproj"
  "src/LiteVerify.Harnesses.LiteBus/LiteVerify.Harnesses.LiteBus.csproj"
)

rm -rf "${OUTPUT_DIR}"
mkdir -p "${OUTPUT_DIR}"

if [[ "${SKIP_BUILD}" != "true" ]]; then
  echo "Building LiteVerify.slnx (Release, Version=${VERSION})..."
  dotnet build "${ROOT_DIR}/LiteVerify.slnx" -c Release "/p:Version=${VERSION}"
fi

echo "Packing ${#PROJECTS[@]} packages into ${OUTPUT_DIR}..."
for proj in "${PROJECTS[@]}"; do
  dotnet pack "${ROOT_DIR}/${proj}" -c Release --no-build --no-restore "/p:Version=${VERSION}" -o "${OUTPUT_DIR}"
done

echo "Validating package contents and metadata..."
python3 - "${OUTPUT_DIR}" "${VERSION}" <<'PY'
import glob, os, sys, zipfile
import xml.etree.ElementTree as ET

out_dir, expected_version = sys.argv[1], sys.argv[2]

expected_runtime = {
    "LiteVerify.Abstractions",
    "LiteVerify",
    "LiteVerify.TestingPlatform",
    "LiteVerify.Extensions.Microsoft.DependencyInjection",
    "LiteVerify.Fixtures.Containers",
    "LiteVerify.Fixtures.Kafka",
    "LiteVerify.Fixtures.MySql",
    "LiteVerify.Fixtures.PostgreSql",
    "LiteVerify.Fixtures.RabbitMq",
    "LiteVerify.Fixtures.Roslyn",
    "LiteVerify.Fixtures.Sqlite",
    "LiteVerify.Fixtures.SqlServer",
    "LiteVerify.Fixtures.Workspace",
    "LiteVerify.Snapshots",
    "LiteVerify.Theorems.Z3",
    "LiteVerify.Harnesses.LiteBus",
}
expected_all = expected_runtime | {"LiteVerify.SourceGen"}

nupkgs = sorted(glob.glob(os.path.join(out_dir, "*.nupkg")))
snupkgs = sorted(glob.glob(os.path.join(out_dir, "*.snupkg")))

errors = []
found_ids = set()

if len(nupkgs) != len(expected_all):
    errors.append(f"Expected {len(expected_all)} .nupkg files, found {len(nupkgs)}.")

if len(snupkgs) != len(expected_runtime):
    errors.append(f"Expected {len(expected_runtime)} .snupkg files, found {len(snupkgs)}.")

for pkg_path in nupkgs:
    with zipfile.ZipFile(pkg_path) as zf:
        names = set(zf.namelist())
        nuspecs = [n for n in names if n.endswith(".nuspec")]
        if len(nuspecs) != 1:
            errors.append(f"{pkg_path}: expected 1 nuspec, found {len(nuspecs)}")
            continue

        root = ET.fromstring(zf.read(nuspecs[0]))
        ns = {"n": root.tag.split("}")[0].strip("{")} if "}" in root.tag else {}
        def find_text(path):
            el = root.find(path, ns) if ns else root.find(path.replace("n:", ""))
            return (el.text or "").strip() if el is not None else ""

        pkg_id = find_text("n:metadata/n:id")
        pkg_ver = find_text("n:metadata/n:version")
        authors = find_text("n:metadata/n:authors")
        desc = find_text("n:metadata/n:description")
        lic = find_text("n:metadata/n:license")
        readme = find_text("n:metadata/n:readme")
        icon = find_text("n:metadata/n:icon")
        repo = root.find("n:metadata/n:repository", ns) if ns else root.find("metadata/repository")

        found_ids.add(pkg_id)

        if pkg_ver != expected_version:
            errors.append(f"{pkg_id}: version '{pkg_ver}' != expected '{expected_version}'")
        if authors != "LiteNova Solutions":
            errors.append(f"{pkg_id}: authors '{authors}' != 'LiteNova Solutions'")
        if lic != "MIT":
            errors.append(f"{pkg_id}: license '{lic}' != 'MIT'")
        if not desc:
            errors.append(f"{pkg_id}: empty description")
        if readme != "README.md" or "README.md" not in names:
            errors.append(f"{pkg_id}: missing packed README.md")
        else:
            readme_text = zf.read("README.md").decode("utf-8", errors="replace")
            if not readme_text.startswith(f"# {pkg_id}"):
                errors.append(f"{pkg_id}: packed README.md does not start with '# {pkg_id}'")
        if icon != "icon.png" or "icon.png" not in names:
            errors.append(f"{pkg_id}: missing packed icon.png")
        if repo is None or repo.attrib.get("url") != "https://github.com/Litenova-Solutions/LiteVerify":
            errors.append(f"{pkg_id}: invalid repository url")

        deps = root.findall(".//n:dependency", ns) if ns else root.findall(".//dependency")
        dep_ids = {d.attrib["id"] for d in deps}

        if pkg_id == "LiteVerify.Abstractions" and dep_ids:
            errors.append(f"LiteVerify.Abstractions must have zero NuGet dependencies, found: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify" and dep_ids != {"LiteVerify.Abstractions"}:
            errors.append(f"LiteVerify must depend only on LiteVerify.Abstractions, found: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.Extensions.Microsoft.DependencyInjection" and dep_ids != {"LiteVerify.Abstractions", "LiteVerify"}:
            errors.append(f"{pkg_id} unexpected dependencies: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.Fixtures.Workspace" and dep_ids != {"LiteVerify.Abstractions"}:
            errors.append(f"LiteVerify.Fixtures.Workspace must depend only on LiteVerify.Abstractions, found: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.Snapshots" and dep_ids != {"LiteVerify.Abstractions"}:
            errors.append(f"LiteVerify.Snapshots must depend only on LiteVerify.Abstractions, found: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.Fixtures.Roslyn" and dep_ids != {"LiteVerify.Abstractions", "Microsoft.CodeAnalysis.CSharp"}:
            errors.append(f"LiteVerify.Fixtures.Roslyn must depend only on LiteVerify.Abstractions and Microsoft.CodeAnalysis.CSharp, found: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.Fixtures.Containers" and dep_ids != {"LiteVerify.Abstractions", "LiteVerify", "Testcontainers"}:
            errors.append(f"LiteVerify.Fixtures.Containers unexpected dependencies: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.Fixtures.PostgreSql" and dep_ids != {"LiteVerify.Abstractions", "LiteVerify", "LiteVerify.Fixtures.Containers", "Npgsql", "Testcontainers.PostgreSql"}:
            errors.append(f"LiteVerify.Fixtures.PostgreSql unexpected dependencies: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.Fixtures.SqlServer" and dep_ids != {"LiteVerify.Abstractions", "LiteVerify", "LiteVerify.Fixtures.Containers", "Microsoft.Data.SqlClient", "Testcontainers.MsSql"}:
            errors.append(f"LiteVerify.Fixtures.SqlServer unexpected dependencies: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.Fixtures.MySql" and dep_ids != {"LiteVerify.Abstractions", "LiteVerify", "LiteVerify.Fixtures.Containers", "MySqlConnector", "Testcontainers.MySql"}:
            errors.append(f"LiteVerify.Fixtures.MySql unexpected dependencies: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.Fixtures.RabbitMq" and dep_ids != {"LiteVerify.Abstractions", "LiteVerify", "LiteVerify.Fixtures.Containers", "RabbitMQ.Client", "Testcontainers.RabbitMq"}:
            errors.append(f"LiteVerify.Fixtures.RabbitMq unexpected dependencies: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.Fixtures.Kafka" and dep_ids != {"LiteVerify.Abstractions", "LiteVerify", "LiteVerify.Fixtures.Containers", "Confluent.Kafka", "Testcontainers.Kafka", "Testcontainers.Redpanda"}:
            errors.append(f"LiteVerify.Fixtures.Kafka unexpected dependencies: {sorted(dep_ids)}")

        if pkg_id == "LiteVerify.SourceGen":
            if "analyzers/dotnet/cs/LiteVerify.SourceGen.dll" not in names:
                errors.append("LiteVerify.SourceGen missing analyzers/dotnet/cs/LiteVerify.SourceGen.dll")
            if "buildTransitive/LiteVerify.SourceGen.props" not in names:
                errors.append("LiteVerify.SourceGen missing buildTransitive/LiteVerify.SourceGen.props")
            if dep_ids:
                errors.append(f"LiteVerify.SourceGen should suppress runtime dependencies, found: {sorted(dep_ids)}")
            dev_dep = find_text("n:metadata/n:developmentDependency")
            if dev_dep.lower() != "true":
                errors.append("LiteVerify.SourceGen must set developmentDependency=true")
        else:
            dll = f"lib/net11.0/{pkg_id}.dll"
            xml = f"lib/net11.0/{pkg_id}.xml"
            if dll not in names:
                errors.append(f"{pkg_id} missing {dll}")
            if xml not in names:
                errors.append(f"{pkg_id} missing XML documentation file {xml}")

        if pkg_id == "LiteVerify.TestingPlatform":
            if "buildTransitive/LiteVerify.TestingPlatform.props" not in names:
                errors.append("LiteVerify.TestingPlatform missing buildTransitive/LiteVerify.TestingPlatform.props")

if found_ids != expected_all:
    errors.append(f"Package set mismatch. Missing={sorted(expected_all - found_ids)}, Extra={sorted(found_ids - expected_all)}")

if errors:
    for err in errors:
        print(f"ERROR: {err}", file=sys.stderr)
    sys.exit(1)

print(f"Validated {len(nupkgs)} .nupkg and {len(snupkgs)} .snupkg packages at version {expected_version}.")
PY

if [[ "${SKIP_CONSUMER}" == "true" ]]; then
  exit 0
fi

echo "Running NuGet consumer smoke test from local package feed..."
WORK_DIR="$(mktemp -d)"
trap 'rm -rf "${WORK_DIR}"' EXIT

cat > "${WORK_DIR}/NuGet.Config" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local-liteverify" value="${OUTPUT_DIR}" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
EOF

cat > "${WORK_DIR}/global.json" <<'EOF'
{
  "sdk": {
    "version": "11.0.101",
    "rollForward": "latestPatch",
    "allowPrerelease": false
  },
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
EOF

cat > "${WORK_DIR}/ConsumerSmoke.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="LiteVerify.Abstractions" Version="${VERSION}" />
    <PackageReference Include="LiteVerify" Version="${VERSION}" />
    <PackageReference Include="LiteVerify.SourceGen" Version="${VERSION}" />
    <PackageReference Include="LiteVerify.TestingPlatform" Version="${VERSION}" />
    <PackageReference Include="LiteVerify.Extensions.Microsoft.DependencyInjection" Version="${VERSION}" />
    <PackageReference Include="LiteVerify.Fixtures.Sqlite" Version="${VERSION}" />
    <PackageReference Include="LiteVerify.Fixtures.Workspace" Version="${VERSION}" />
    <PackageReference Include="LiteVerify.Snapshots" Version="${VERSION}" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="11.0.1" />
  </ItemGroup>
</Project>
EOF

cat > "${WORK_DIR}/Program.cs" <<'EOF'
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Extensions.Microsoft.DependencyInjection;
using LiteVerify.Fixtures.Sqlite;
using LiteVerify.Fixtures.Sqlite.Host;
using LiteVerify.Fixtures.Sqlite.Templates;
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseSqlite(
            new SqliteTemplateOptions(),
            sqlite => sqlite.RegisterTemplate<CounterTemplate, CounterState>(options => new CounterTemplate(options)));
});

public sealed class CounterState
{
    public required SqliteLeaseContext Lease { get; init; }
}

public sealed class CounterTemplate : SqliteTemplate<CounterState>
{
    public CounterTemplate(SqliteTemplateOptions options)
        : base(options)
    {
    }

    protected override async ValueTask SeedTemplateAsync(SqliteSeedContext context, CancellationToken cancellationToken)
    {
        await using var conn = await context.OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "CREATE TABLE items (id INTEGER PRIMARY KEY); INSERT INTO items (id) VALUES (1);";
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    protected override ValueTask<CounterState> CreateLeaseStateAsync(SqliteLeaseContext context, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new CounterState { Lease = context });
    }
}

[Tag("consumer")]
public sealed class ConsumerVerificationSuite
{
    [Test]
    [Case(2, 3, 5)]
    public void Addition_ReturnsSum(int a, int b, int expected)
    {
        Expect.That(a + b).IsEqualTo(expected);
    }

    [Simulation(Runs = 10, MaxSteps = 5)]
    public void DependencyInjectionClock_AdvancesDeterministically(SimulationContext sim)
    {
        var services = new ServiceCollection();
        services.UseLiteVerifyClock(sim.Clock);
        using var provider = services.BuildServiceProvider();
        var tp = provider.GetRequiredService<TimeProvider>();
        var before = tp.GetUtcNow();
        sim.Clock.Advance(TimeSpan.FromHours(1));
        Expect.That(tp.GetUtcNow()).IsEqualTo(before.AddHours(1));
    }

    [Test]
    [UseFixture<CounterTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask SqliteFixture_ReadsSeededRow(FixtureLease<CounterState> lease, CancellationToken cancellationToken)
    {
        var cmd = lease.State.Lease.SavepointConnection!.CreateCommand();
        cmd.Transaction = lease.State.Lease.SavepointTransaction;
        cmd.CommandText = "SELECT COUNT(*) FROM items;";
        var count = Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellationToken));
        Expect.That(count).IsEqualTo(1L);
    }
}
EOF

dotnet restore "${WORK_DIR}/ConsumerSmoke.csproj" --packages "${WORK_DIR}/packages" --configfile "${WORK_DIR}/NuGet.Config"
dotnet build "${WORK_DIR}/ConsumerSmoke.csproj" -c Release --no-restore
dotnet run --project "${WORK_DIR}/ConsumerSmoke.csproj" -c Release --no-build -- --report-json "${WORK_DIR}/report.json"
test -s "${WORK_DIR}/report.json"
dotnet test --project "${WORK_DIR}/ConsumerSmoke.csproj" -c Release --no-build
echo "NuGet consumer smoke test succeeded."
