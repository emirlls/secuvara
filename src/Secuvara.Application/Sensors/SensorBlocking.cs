using System.Net;
using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

/// <param name="State">Whether its machine blocks addresses.</param>
/// <param name="Addresses">The addresses that its machine refuses, as it reported.</param>
/// <param name="ConnectedFrom">Where the sensor connects from, or null when it is on the machine of the server.</param>
public sealed record SensorBlocking(BlockingState State, IReadOnlyList<string> Addresses, IPAddress? ConnectedFrom = null);
