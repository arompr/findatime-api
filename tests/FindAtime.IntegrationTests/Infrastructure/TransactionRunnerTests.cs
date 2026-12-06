using Microsoft.Extensions.DependencyInjection;

[Collection(PostgresCollection.Name)]
public class TransactionRunnerTests : IAsyncLifetime
{
    private readonly PostgresFixture _postgres;
    private readonly Guid _organizerGuid = Guid.NewGuid();
    private readonly List<string> _createdPublicIds = [];
    private ServiceProvider _provider = default!;

    public TransactionRunnerTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    public Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddFindAtimeServices(_postgres.ConnectionString);
        _provider = services.BuildServiceProvider();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        foreach (string publicId in _createdPublicIds)
        {
            if (await EventExists(publicId))
            {
                await using var scope = _provider.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<DeleteEvent>().Execute(publicId, _organizerGuid);
            }
        }

        await _provider.DisposeAsync();
    }

    [Fact]
    public async Task Run_WhenTheWorkReturns_ShouldCommit()
    {
        string publicId = await RunCreatingAnEvent(thenThrow: null);

        Assert.True(await EventExists(publicId));
    }

    [Fact]
    public async Task Run_WhenTheWorkThrowsAnUnlistedException_ShouldRollBack()
    {
        string publicId = await RunCreatingAnEvent(thenThrow: new InvalidOperationException("boom"));

        Assert.False(await EventExists(publicId));
    }

    [Fact]
    public async Task Run_WhenTheWorkThrowsAListedException_ShouldCommitAndRethrow()
    {
        string publicId = await RunCreatingAnEvent(thenThrow: new InvalidPinException("anyone"));

        Assert.True(await EventExists(publicId));
    }

    private async Task<string> RunCreatingAnEvent(Exception? thenThrow)
    {
        await using var scope = _provider.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<TransactionRunner>();
        var createEvent = scope.ServiceProvider.GetRequiredService<CreateEvent>();
        string? publicId = null;

        Task<bool> Work() => Create();

        async Task<bool> Create()
        {
            var created = await createEvent.Execute(TestEvents.Name, _organizerGuid.ToString(), TestEvents.OrganizerName, false);
            publicId = created.PublicId;
            _createdPublicIds.Add(publicId);
            if (thenThrow is not null)
                throw thenThrow;
            return true;
        }

        if (thenThrow is null)
        {
            await runner.Run(Work, [typeof(InvalidPinException)]);
        }
        else
        {
            var thrown = await Assert.ThrowsAnyAsync<Exception>(() => runner.Run(Work, [typeof(InvalidPinException)]));
            Assert.Same(thenThrow, thrown);
        }

        return publicId!;
    }

    private async Task<bool> EventExists(string publicId)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EventRepository>().GetByPublicId(publicId) is not null;
    }
}
