using BusinessLogic.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Presentation.Services;
using Presentation.ViewModels.Components;
using Presentation.ViewModels.Pages;

namespace Presentation
{
    public static class PresentationConfiguration
    {
        public static IServiceCollection AddOmniPortPresentation(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.Configure<UploadLimits>(
                configuration.GetSection("UploadLimits"));

            services.AddScoped<ITransformationExecutionService, TransformationExecutor>();
            services.AddScoped<TemplateSchemaInferenceService>();

            services.AddScoped<LoginViewModel>();
            services.AddScoped<ErrorViewModel>();
            services.AddScoped<TemplateEditorViewModel>();
            services.AddScoped<JoinTemplatesViewModel>();
            services.AddScoped<TransformationViewModel>();

            services.AddSingleton<IAppSyncContext, AppSyncContext>();

            return services;
        }
    }
}
