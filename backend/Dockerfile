FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props Tms.sln ./
COPY src/ src/
COPY tests/ tests/
RUN dotnet restore src/Bootstrapper/Tms.Bootstrapper/Tms.Bootstrapper.csproj
# OpenAPI build-time generation is skipped in the image (openapi.json is committed next to the solution).
RUN dotnet publish src/Bootstrapper/Tms.Bootstrapper/Tms.Bootstrapper.csproj -c Release -o /app/publish --no-restore -p:OpenApiGenerateDocuments=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
# Fonts for invoice PDFs (QuestPDF uses environment fonts; DejaVu covers Serbian Latin letters).
RUN apt-get update && apt-get install -y --no-install-recommends fonts-dejavu-core fontconfig libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
COPY seed/ seed/
EXPOSE 8080
ENTRYPOINT ["dotnet", "Tms.Bootstrapper.dll"]
