FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Vulcanova.Lantern/Vulcanova.Lantern.csproj Vulcanova.Lantern/
RUN dotnet restore Vulcanova.Lantern/Vulcanova.Lantern.csproj
COPY Vulcanova.Lantern/ Vulcanova.Lantern/
RUN dotnet publish Vulcanova.Lantern/Vulcanova.Lantern.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
RUN mkdir /data && chown $APP_UID /data
ENV Lantern__DataDirectory=/data
VOLUME /data
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Vulcanova.Lantern.dll"]
