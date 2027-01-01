using System;

namespace Identity.Application.Models.Devices;

/// <summary>
/// Number of clients on a day.
/// </summary>
/// <param name="Day">The UTC day.</param>
/// <param name="Total">Number of registered clients at the end of the day.</param>
/// <param name="Registered">Number of clients registered on the day.</param>
/// <param name="DeletedByAdmin">Number of clients deleted by an admin on the day.</param>
/// <param name="DeletedByClient">Number of clients, which removed their registration on the day.</param>
/// <param name="Active">Number of clients, which used the app on the day.</param>
public record ClientStatisticsDay(DateOnly Day, int Total, int Registered, int DeletedByAdmin, int DeletedByClient, int Active);
