using FarmManagement.API.Common;
using FarmManagement.API.Data;
using FarmManagement.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FarmManagement.API.Controllers
{
    /// <summary>Lets the Owner check that email (Outlook) is working, without waiting for a password reset.</summary>
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Policy = Permissions.RolesPermissionsManage)]
    public class EmailController : ControllerBase
    {
        private readonly IEmailSender _emailSender;
        private readonly ApplicationDbContext _context;

        public EmailController(IEmailSender emailSender, ApplicationDbContext context)
        {
            _emailSender = emailSender;
            _context = context;
        }

        [HttpGet("status")]
        public IActionResult Status() =>
            Ok(new { provider = _emailSender.ProviderName, configured = _emailSender.IsConfigured });

        /// <summary>Sends a short test message to the logged-in Owner's own email address.</summary>
        [HttpPost("test")]
        public async Task<IActionResult> SendTest(CancellationToken ct)
        {
            var user = await User.GetCurrentUserAsync(_context, ct);
            if (user is null) return Unauthorized(new { message = "Unable to identify the logged-in user." });

            if (!_emailSender.IsConfigured)
            {
                return BadRequest(new
                {
                    message = "Email is not set up yet. Follow EMAIL-OUTLOOK-SETUP.md, restart the API, then try again.",
                    provider = _emailSender.ProviderName
                });
            }

            try
            {
                await _emailSender.SendAsync(
                    user.Email,
                    "AI FARM email test",
                    "<p>This is a test message from AI FARM. If you can read this in Outlook, email is working.</p>",
                    ct);
            }
            catch (InvalidOperationException ex)
            {
                return StatusCode(StatusCodes.Status502BadGateway, new { message = ex.Message, provider = _emailSender.ProviderName });
            }

            return Ok(new { message = $"Test email sent to {user.Email}. Check your Outlook inbox (and Junk).", provider = _emailSender.ProviderName });
        }
    }
}
