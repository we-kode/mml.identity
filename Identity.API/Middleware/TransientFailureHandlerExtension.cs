using Microsoft.AspNetCore.Builder;

namespace Identity.Middleware
{
  /// <summary>
  /// Registers the <see cref="TransientFailureHandler"/> middleware.
  /// </summary>
  public static class TransientFailureHandlerExtension
  {
    /// <summary>
    /// Answers requests failing due to transient database or message bus outages with 503 Service Unavailable.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder.</returns>
    public static IApplicationBuilder UseTransientFailureHandling(this IApplicationBuilder app)
    {
      app.UseMiddleware<TransientFailureHandler>();
      return app;
    }
  }
}
