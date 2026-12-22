# Tidhold server image for the load tests (scripts/Test-Load.ps1). The build context is the folder that holds the
# self-contained linux-x64 publication of the server in a "server" subfolder.
#
# Closer to a real installation than the development host: Debian 12 as in the installation guide, libvips for thumbnails,
# a non-root account and the workstation GC that the systemd unit sets. The server runs without bubblewrap here because an
# unprivileged container cannot create its namespaces. The thumbnail process still runs as a separate process in the same
# memory and processor limits, as it does on a real machine.
#
# iproute2 lets the script shape the network of the container (tc), procps lets it find the server process, and fio and
# openssl measure the disk and the processor the way the capacity page asks readers to measure theirs.
FROM debian:12
RUN apt-get update -qq \
    && apt-get install -y -qq --no-install-recommends ca-certificates curl openssl libvips42 libvips-tools iproute2 procps fio tini >/dev/null \
    && rm -rf /var/lib/apt/lists/* \
    && useradd --system --home-dir /var/lib/tidhold --shell /usr/sbin/nologin tidhold \
    && install -d -o tidhold -g tidhold -m 700 /var/lib/tidhold
COPY server /opt/tidhold/server
ENV DOTNET_gcServer=0 \
    Urls=http://0.0.0.0:5000 \
    Tidhold__Storage__DataDirectory=/var/lib/tidhold
WORKDIR /opt/tidhold/server
USER tidhold
ENTRYPOINT ["/usr/bin/tini", "--", "/opt/tidhold/server/Tidhold.Server"]
