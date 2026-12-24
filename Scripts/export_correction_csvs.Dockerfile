FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS builder

COPY ./ /kafe/src

ARG KAFE_VERSION=""

RUN if [ -n "$KAFE_VERSION" ]; then extra_args="-p:Version=$KAFE_VERSION -p:GitVersion=false"; fi; \
    dotnet restore --locked-mode /kafe/src/Api/Kafe.Api.csproj && \
    dotnet publish --no-restore /kafe/src/Api/Kafe.Api.csproj \
                    --configuration Release \
                    --output /kafe/publish \
                    --runtime linux-musl-x64 \
                    --self-contained false \
                    ${extra_args}

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine

ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
RUN apk add --no-cache icu-data-full icu-libs krb5-libs

COPY --from=builder /kafe/publish /app
WORKDIR /app
CMD ["/app/Kafe.Api"]
