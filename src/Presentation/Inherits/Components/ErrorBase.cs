using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Presentation.ViewModels.Components;

namespace Presentation.Inherits.Components
{
    public class ErrorBase : ComponentBase
    {
        [Inject]
        protected ErrorViewModel ViewModel { get; set; } = null!;

        [CascadingParameter]
        protected HttpContext? HttpContext { get; set; }

        protected override void OnInitialized()
        {
            ViewModel.Initialize(HttpContext);
        }
    }
}
