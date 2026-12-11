using Bybit.Net.Interfaces.Clients;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Exchanges.Bybit;

[TestFixture]
public class BybitRegistrarTests
{
    // The client of the sockets puts a new subscription on a connection of its own that has room, so the books share one with the candles
    // unless they have a client of their own.
    [Test]
    public void The_order_books_have_a_client_of_the_sockets_of_their_own()
    {
        IServiceCollection services = new ServiceCollection().AddLogging().AddMetrics();
        BybitRegistrar.Configure(new ConfigurationBuilder().Build(), services);
        using ServiceProvider provider = services.BuildServiceProvider();

        IBybitSocketClient shared = provider.GetRequiredService<IBybitSocketClient>();
        IBybitSocketClient books = provider.GetRequiredKeyedService<IBybitSocketClient>(BybitRegistrar.OrderBookSockets);

        Assert.Multiple(() =>
        {
            Assert.That(books, Is.Not.SameAs(shared));
            Assert.That(provider.GetRequiredService<IBybitOrderBookStreamClient>(), Is.InstanceOf<BybitOrderBookStreamClient>());
        });
    }
}