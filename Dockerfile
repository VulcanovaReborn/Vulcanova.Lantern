FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Vulcanova.Lantern/Vulcanova.Lantern.csproj Vulcanova.Lantern/
RUN dotnet restore Vulcanova.Lantern/Vulcanova.Lantern.csproj
COPY Vulcanova.Lantern/ Vulcanova.Lantern/
RUN dotnet publish Vulcanova.Lantern/Vulcanova.Lantern.csproj -c Release -o /app --no-restore /p:UseAppHost=false
RUN mkdir /data

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
COPY --from=build --chown=$APP_UID /data /data
ENV Lantern__DataDirectory=/data
VOLUME /data
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Vulcanova.Lantern.dll"]
