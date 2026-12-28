using Microsoft.AspNetCore.Components;
using BusinessLogic.Records;
using Presentation.ViewModels.Components;

namespace Presentation.Inherits.Components
{
    public class SourceFieldTreeBase : ComponentBase
    {
        [Parameter]
        public TemplateFieldDto Node { get; set; } = null!;

        protected SourceFieldTreeViewModel ViewModel { get; } = new();

        protected override void OnParametersSet()
        {
            ViewModel.Bind(Node);
        }
    }
}
