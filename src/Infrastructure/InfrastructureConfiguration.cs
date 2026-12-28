using BusinessLogic.Interfaces;
using Infrastructure.Auth;
using Infrastructure.Parsers;
using Infrastructure.Persistence;
using Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure
{
    public static class InfrastructureConfiguration
    {
        public static IServiceCollection AddOmniPortInfrastructure(
            this IServiceCollection services,
            string connectionString)
        {
            services.AddDbContext<OmniPortDataContext>(options =>
                options.UseSqlite(connectionString));

            services.AddDbContext<AppIdentityDbContext>(options =>
                options.UseSqlite(connectionString));

            services.AddScoped<IImportParserFactory, ImportParserFactory>();
            services.AddScoped<ITemplateManager, TemplateManager>();
            services.AddScoped<IConversionHistoryReader, ConversionHistoryReader>();
            services.AddScoped<IWatchCheckStore, WatchCheckStore>();
            services.AddScoped<ISampleTemplateWriter, SampleTemplateWriter>();
            services.AddScoped<ITransformationManager, TransformationManager>();
            services.AddScoped<MappingVersionStore>();
            services.AddScoped<IMappingVersions>(provider => provider.GetRequiredService<MappingVersionStore>());
            services.AddSingleton<ISourceFingerprintStore, InMemorySourceFingerprintStore>();
            services.AddSingleton<IRemoteSourceClient, PublicRemoteSourceClient>();
            services.AddSingleton<UrlContentFetcher>();

            return services;
        }
    }
}
