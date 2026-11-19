# The email provider's stub as an image: WireMock.Net with the very mappings this service's tests answer by, for a
# deployment without this repository (the platform's compose on localhost and its CI). Nothing is ever sent; the
# request journal (/__admin/requests) holds what would have been. The base image is pinned by digest, the version the
# tests run in process.
FROM sheyenrath/wiremock.net-alpine:2.30.0@sha256:2171ccd77417405288ef1dd6ac5df0303377e3f2584fed04ecde14789fea3da5
COPY mappings /app/__admin/mappings
# The runtime image's own unprivileged user; a container may bind port 80 without a capability.
USER 1654
CMD ["--ReadStaticMappings", "true", "--WireMockLogger", "WireMockConsoleLogger"]
