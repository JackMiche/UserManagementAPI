using UserManagementAPI.Data;
using UserManagementAPI.Middleware;
using UserManagementAPI.Models;

var builder = WebApplication.CreateBuilder(args);

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// The store keeps the data in memory for the lifetime of the app.
builder.Services.AddSingleton<UserStore>();

var app = builder.Build();

// Middleware pipeline (registration order matters):
//   1. Error handling first, so it wraps every middleware downstream.
//   2. Authentication next, so only valid tokens reach the API.
//   3. Request logging last (innermost).
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<TokenAuthenticationMiddleware>();
app.UseMiddleware<RequestLoggingMiddleware>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

var users = app.MapGroup("/api/users").WithTags("Users");

// GET /api/users -> list every user.
users.MapGet("/", (UserStore store) =>
        Results.Ok(store.GetAll()))
    .WithName("GetUsers");

// GET /api/users/{id} -> single user or 404.
users.MapGet("/{id:int}", (int id, UserStore store) =>
{
    var user = store.GetById(id);
    return user is not null
        ? Results.Ok(user)
        : Results.NotFound(new { message = $"User with id {id} was not found." });
})
    .WithName("GetUserById");

// POST /api/users -> create a user, 201 with a Location header.
users.MapPost("/", (CreateUserRequest request, UserStore store) =>
{
    var errors = UserRequestValidator.Validate(
        request.FirstName, request.LastName, request.Email, request.Department);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    var email = request.Email.Trim();
    if (store.EmailExists(email))
    {
        return Results.Conflict(new { message = $"A user with email '{email}' already exists." });
    }

    var created = store.Add(request);
    return Results.Created($"/api/users/{created.Id}", created);
})
    .WithName("CreateUser");

// PUT /api/users/{id} -> update an existing user, 404 if missing.
users.MapPut("/{id:int}", (int id, UpdateUserRequest request, UserStore store) =>
{
    var errors = UserRequestValidator.Validate(
        request.FirstName, request.LastName, request.Email, request.Department);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    // A missing target wins over an email conflict: a PUT to an unknown id is
    // always a 404, regardless of what the body contains.
    if (!store.Exists(id))
    {
        return Results.NotFound(new { message = $"User with id {id} was not found." });
    }

    var email = request.Email.Trim();
    if (store.EmailExists(email, excludeUserId: id))
    {
        return Results.Conflict(new { message = $"A user with email '{email}' already exists." });
    }

    var updated = store.Update(id, request);
    return updated is not null
        ? Results.Ok(updated)
        : Results.NotFound(new { message = $"User with id {id} was not found." });
})
    .WithName("UpdateUser");

// DELETE /api/users/{id} -> remove a user, 204 on success.
users.MapDelete("/{id:int}", (int id, UserStore store) =>
        store.Delete(id)
            ? Results.NoContent()
            : Results.NotFound(new { message = $"User with id {id} was not found." }))
    .WithName("DeleteUser");

app.Run();
