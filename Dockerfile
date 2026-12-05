# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY UniPlan.sln ./
COPY .config/ .config/
COPY src/UniPlan.Domain/UniPlan.Domain.csproj src/UniPlan.Domain/
COPY src/UniPlan.Application/UniPlan.Application.csproj src/UniPlan.Application/
COPY src/UniPlan.Infrastructure/UniPlan.Infrastructure.csproj src/UniPlan.Infrastructure/
COPY src/UniPlan.API/UniPlan.API.csproj src/UniPlan.API/
RUN dotnet restore src/UniPlan.API/UniPlan.API.csproj && dotnet tool restore

COPY src/ src/

# Creates the initial EF Core migration if the repository does not contain one yet.
RUN if [ ! -d src/UniPlan.Infrastructure/Persistence/Migrations ]; then \
      dotnet ef migrations add InitialCreate \
        --project src/UniPlan.Infrastructure --startup-project src/UniPlan.API \
        --output-dir Persistence/Migrations; \
    fi

RUN dotnet publish src/UniPlan.API/UniPlan.API.csproj -c Release -o /app/publish --no-restore

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "UniPlan.API.dll"]
