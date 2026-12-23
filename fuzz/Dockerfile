# AFL++ with the .NET runtime and the SharpFuzz instrumenter, to fuzz Tidhold's parsers (ADR 0053).
# Built by scripts/Test-Fuzz.ps1. Nothing from this image is shipped.
FROM aflplusplus/aflplusplus:latest

ARG DOTNET_CHANNEL=10.0
ARG SHARPFUZZ_VERSION=2.3.0

RUN apt-get update && apt-get install -y --no-install-recommends curl ca-certificates libicu-dev && rm -rf /var/lib/apt/lists/* \
    && curl -sSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh \
    && bash /tmp/dotnet-install.sh --channel "$DOTNET_CHANNEL" --install-dir /usr/share/dotnet \
    && ln -sf /usr/share/dotnet/dotnet /usr/local/bin/dotnet \
    && rm /tmp/dotnet-install.sh \
    && dotnet tool install --tool-path /usr/local/bin SharpFuzz.CommandLine --version "$SHARPFUZZ_VERSION"

ENV DOTNET_ROOT=/usr/share/dotnet \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    AFL_SKIP_BIN_CHECK=1 \
    AFL_SKIP_CPUFREQ=1 \
    AFL_I_DONT_CARE_ABOUT_MISSING_CRASHES=1 \
    AFL_NO_UI=1

COPY run-fuzz.sh /usr/local/bin/run-fuzz.sh
RUN chmod 0755 /usr/local/bin/run-fuzz.sh && useradd --create-home --shell /usr/sbin/nologin fuzz

# The parsers run on hostile input: a defect they hide must not get root in the container.
USER fuzz
ENTRYPOINT ["/usr/local/bin/run-fuzz.sh"]
