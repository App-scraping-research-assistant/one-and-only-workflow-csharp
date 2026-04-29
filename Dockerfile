# syntax=docker/dockerfile:1.6
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY src/Asra.Workers/Asra.Workers.csproj src/Asra.Workers/
RUN dotnet restore src/Asra.Workers/Asra.Workers.csproj
COPY . .
RUN dotnet publish src/Asra.Workers/Asra.Workers.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Asra.Workers.dll"]
