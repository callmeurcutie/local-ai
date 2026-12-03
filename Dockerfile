FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/NetAdminKI/NetAdminKI.csproj src/NetAdminKI/
RUN dotnet restore src/NetAdminKI/NetAdminKI.csproj
COPY src/ src/
RUN dotnet publish src/NetAdminKI/NetAdminKI.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    TZ=Europe/Berlin
RUN mkdir -p /keys && chown "$APP_UID" /keys
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "NetAdminKI.dll"]