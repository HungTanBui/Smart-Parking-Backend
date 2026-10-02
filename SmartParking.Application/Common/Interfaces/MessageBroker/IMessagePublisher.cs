namespace SmartParking.Application.Common.Interfaces.MessageBroker;

public interface IMessagePublisher
{
    Task PublishAsync<T>(string topic, T message, CancellationToken cancellationToken = default) where T : class;
}
