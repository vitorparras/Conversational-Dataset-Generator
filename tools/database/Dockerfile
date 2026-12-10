# PostgreSQL with the pgaudit extension preloaded; base pinned by tag and digest.
# pgaudit carries no version here (#733), as strace and openssl carry none in the start image (#728): the repository drops a
# version when a newer one replaces it, and a pinned one broke the build without a change in the repository. The package is the
# one for the server's major version, so it follows the 17 of the base; the version the build got is printed in the build log.
FROM postgres:17.11-bookworm@sha256:3645570cccdfa447589da9f57dd740faa29b30938e861289a5574b6ca6b03826

USER root

RUN set -eux; \
    apt-get -o Acquire::Retries=3 update; \
    apt-get -o Acquire::Retries=3 install -y --no-install-recommends postgresql-17-pgaudit; \
    dpkg-query -W -f='pacote instalado: ${Package}=${Version}\n' postgresql-17-pgaudit; \
    rm -rf /var/lib/apt/lists/*

# Every cluster initdb creates from the sample loads pgaudit, whatever command the container gets.
RUN set -eux; \
    sed -ri "s!^#?(shared_preload_libraries)\s*=\s*'[^']*'!\1 = 'pgaudit'!" \
        /usr/share/postgresql/postgresql.conf.sample; \
    grep -F "shared_preload_libraries = 'pgaudit'" /usr/share/postgresql/postgresql.conf.sample

# The server's own record of what the application does: reads and writes, as csvlog in a directory outside the data directory, which
# the server writes and its group reads, in UTC, which the reader of the log requires. Every statement that changes data or schema is logged
# as text before it runs, so a refused DDL or TRUNCATE is there too, and never a parameter of a statement, nor an error with its detail,
# which names the row. Rotation never deletes.
RUN set -eux; \
    install -d -o postgres -g postgres -m 0750 /var/log/postgresql; \
    printf '%s\n' \
        "logging_collector = on" \
        "log_destination = 'csvlog'" \
        "log_directory = '/var/log/postgresql'" \
        "log_file_mode = 0640" \
        "log_truncate_on_rotation = off" \
        "pgaudit.log = 'read, write'" \
        "pgaudit.log_relation = on" \
        "pgaudit.log_parameter = off" \
        "log_parameter_max_length = 0" \
        "log_parameter_max_length_on_error = 0" \
        "log_min_messages = log" \
        "log_statement = 'mod'" \
        "log_timezone = 'UTC'" \
        >> /usr/share/postgresql/postgresql.conf.sample

# The channel is encrypted: whoever runs the image mounts the server's certificate and key (owned by postgres, key in mode 600) at
# these paths, and without them the server does not start.
RUN set -eux; \
    printf '%s\n' \
        "ssl = on" \
        "ssl_cert_file = '/etc/postgresql/tls/server.crt'" \
        "ssl_key_file = '/etc/postgresql/tls/server.key'" \
        >> /usr/share/postgresql/postgresql.conf.sample

COPY --chown=postgres:postgres init/ /docker-entrypoint-initdb.d/

USER postgres

# TCP only answers once initialization is over: the temporary server listens on the socket alone.
HEALTHCHECK --interval=5s --timeout=5s --start-period=60s --retries=12 \
    CMD ["pg_isready", "--host=127.0.0.1", "--port=5432", "--quiet"]
