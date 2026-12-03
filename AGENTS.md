# Backend Rules

Applies to everything under `smart-parking-backend/`.

## API contract (read before coding)
Source of truth: `smart-parking-documents/SPS_BackEnd/Sprint2_API_Design_Document.md` (relative to workspace root, or `../smart-parking-documents/SPS_BackEnd/Sprint2_API_Design_Document.md`).

Before designing or changing any controller, endpoint, DTO, entity, or handler:
1. Look up the endpoint: route, HTTP method, headers, route/query params, body, and the `ApiResponse<T>` response shape.
2. Match the contract exactly: DTO property names and types, status codes (200, 201, 400, 401, 403, 404, 409...), business error codes, validation rules.
3. Do not rename fields, add or remove fields, or change routes. Any contract change needs the user's approval first.

## Clean Architecture
- **Domain**: entities, value objects, domain events. No framework or external dependencies.
- **Application**: use cases, MediatR commands/queries, DTOs, interfaces, FluentValidation validators.
- **Infrastructure**: DbContext, repositories, mail, external APIs, message queue.
- **API**: controllers/minimal APIs, DI, middleware, filters.
- Dependencies point inward only: API/Infrastructure -> Application -> Domain.
- Controllers stay thin and delegate to MediatR.

## Conventions
- Endpoints: lowercase RESTful `/api/v1/{resource}`.
- Errors: RFC 7807 ProblemDetails or the `ApiResponse` wrapper `{ success, message, data, errors }`.
- All I/O (database, network, files) is `async/await` and accepts a `CancellationToken`.
- **Method Documentation (XML Comments)**: Every method/function created or modified in the backend MUST include standard XML documentation comments in English:
  ```csharp
  /// <summary>
  /// Explains what the method does.
  /// </summary>
  /// <param name="paramName">Description of parameter.</param>
  /// <returns>Description of return value.</returns>
  ```
- Anything unrelated to the service you are working on: leave a `//TODO` comment and handle it only when the user asks.

## Gateway and messaging
- Frontend calls everything through the YARP gateway on `8080`. Routes: `/api/auth/{**catch-all}`, `/api/identity/{**catch-all}`.
- Async integration events between services use RabbitMQ.
- Real-time slot status to clients uses SignalR.

## EF Core and migrations
- Never edit or delete an applied migration or snapshot. Add a new one:
  ```bash
  dotnet ef migrations add <MigrationName> -p <Persistence project> -s <API project>
  ```
- Run the database update **only** when you added a migration, or after pulling code that contains new migrations. Not after every `dotnet build`. Run it for each affected service:
  ```bash
  dotnet ef database update -p src/Services/Identity/SmartParking.Identity.Persistence -s src/Services/Identity/SmartParking.Identity.API
  dotnet ef database update -p src/Services/Parking/SmartParking.Parking.Persistence -s src/Services/Parking/SmartParking.Parking.API
  dotnet ef database update -p src/Services/Vehicle/SmartParking.Vehicle.Persistence -s src/Services/Vehicle/SmartParking.Vehicle.API
  ```
- Databases: `SmartParking_Identity`, `SmartParking_Parking`, `SmartParking_Vehicle`.

## Docker and Deployment
- Whenever any code, migrations, or seeders in the backend are modified (and after `dotnet build` and `dotnet test` have passed), you **must** rebuild and restart the corresponding Docker container to ensure the changes take effect immediately:
```bash
# Rebuild and restart the affected service
docker compose up -d --build <service-name>
# Or, if multiple services/gateways are affected:
docker compose up -d --build
```
- Check the container logs after startup (`docker logs --tail 30 <container-name>`) to verify that the service has started successfully and is listening on the appropriate port.

