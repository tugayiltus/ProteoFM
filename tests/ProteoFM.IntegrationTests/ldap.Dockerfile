# The environment that the LDAP tests need on a computer that is not Linux. See tools/test.sh.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-alpine3.24
RUN apk add --no-cache icu-data-full icu-libs libldap openssl tzdata
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
