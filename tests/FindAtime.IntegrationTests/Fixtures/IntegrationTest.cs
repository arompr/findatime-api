using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

public abstract class IntegrationTest : IAsyncLifetime
{
    protected PostgresFixture Postgres { get; }

    protected IServiceScope Scope { get; private set; } = default!;

    private NpgsqlConnection _connection = default!;
    private NpgsqlTransaction _transaction = default!;
    private ServiceProvider _provider = default!;

    protected IntegrationTest(PostgresFixture postgres)
    {
        Postgres = postgres;
    }

    public virtual async Task InitializeAsync()
    {
        _connection = new NpgsqlConnection(Postgres.ConnectionString);
        await _connection.OpenAsync();
        _transaction = await _connection.BeginTransactionAsync();

        var services = new ServiceCollection();
        services.AddScoped<IReadConnectionProvider>(_ => new TransactionalReadConnectionProvider(_connection));
        services.AddDbContext<DbContext>(o => o.UseNpgsql(_connection));
        services.AddScoped<EventRepository>();
        services.AddScoped<ReadEventService>();
        services.AddScoped<ReadAvailabilityService>();
        services.AddScoped<AvailabilityRepository>();
        services.AddSingleton<EventFactory>();
        services.AddSingleton<ParticipantFactory>();
        services.AddSingleton<AvailabilityFactory>();
        services.AddSingleton<PublicIdGenerator>();
        services.AddSingleton<PasscodeGenerator>();
        services.AddSingleton<PasscodeHasher>();
        services.AddSingleton<PasscodeFactory>();
        services.AddSingleton<TimezoneConverter>();
        services.AddSingleton<AvailabilityProjection>();
        services.AddScoped<CreateEvent>();
        services.AddScoped<JoinEvent>();
        services.AddScoped<LeaveEvent>();
        services.AddScoped<UpdateEventParams>();
        services.AddScoped<DeleteEvent>();
        services.AddScoped<ListEventParticipants>();
        services.AddScoped<ClaimParticipant>();
        services.AddScoped<TransactionRunner>();
        services.AddScoped<GetMyParticipant>();
        services.AddScoped<GetEventAvailabilities>();
        services.AddScoped<GetParticipantAvailability>();
        services.AddScoped<SetAvailability>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<GuestTokenGenerator>();
        services.AddSingleton<GuestTokenHasher>();
        services.AddSingleton<GuestTokenFactory>();
        services.AddScoped<GuestRepository>();
        services.AddScoped<ReadGuestService>();
        services.AddScoped<CreateGuest>();
        services.AddScoped<AdoptLegacyGuest>();
        services.AddScoped<RecordGuestActivity>();
        ConfigureServices(services);

        _provider = services.BuildServiceProvider();
        Scope = _provider.CreateScope();

        var db = Scope.ServiceProvider.GetRequiredService<DbContext>();
        await db.Database.UseTransactionAsync(_transaction);
    }

    protected virtual void ConfigureServices(IServiceCollection services) { }

    public virtual async Task DisposeAsync()
    {
        await _transaction.RollbackAsync();
        await _transaction.DisposeAsync();
        await _connection.DisposeAsync();

        await ((IAsyncDisposable)Scope).DisposeAsync();
        await _provider.DisposeAsync();
    }
}
