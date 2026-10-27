using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace SmartParking.Identity.API.Controllers.Base
{
    /// <summary>
    /// Base API Controller following Clean Architecture template.
    /// </summary>
    [ApiController]
    public abstract class ApiControllerBase : ControllerBase
    {
        private ISender? _sender;
        protected ISender Sender => _sender ??= HttpContext.RequestServices.GetRequiredService<ISender>();

        protected ApiControllerBase()
        {
        }

        protected ApiControllerBase(ISender sender)
        {
            _sender = sender;
        }
    }
}
