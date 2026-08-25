using System;
using System.Web.Http;
using System.Net;
using ultrapos.Models;

namespace ultrapos.Controllers
{
    public class OtpController : ApiController
    {
        private string apiKey = "e2b0459a-b54f-11f0-bdde-0200cd936042";  // ✅ No spaces

        // ✅ SEND SMS OTP
        [HttpPost]
        [Route("api/auth/send-otp")]
        public IHttpActionResult SendOTP([FromBody] string mobileNo)
        {
            if (string.IsNullOrWhiteSpace(mobileNo))
                return BadRequest("Mobile number required");

            string otp = new Random().Next(100000, 999999).ToString();

            // Save OTP in DB
            // (your existing DB logic)

            string apiKey = "e2b0459a-b54f-11f0-bdde-0200cd936042";
            string msg = $"Your OTP is {otp}";
            string url = $"https://2factor.in/API/V1/{apiKey}/ADDON_SERVICES/SEND/TSMS/{mobileNo}/{msg}";

            using (var client = new WebClient())
            {
                client.DownloadString(url);
                return Ok("OTP SMS Sent ✅");
            }
        }

        // ✅ VERIFY SMS OTP
        [HttpPost]
        [Route("api/auth/verify-otp")]
        public IHttpActionResult VerifyOTP(OTPModel model)
        {
            if (string.IsNullOrWhiteSpace(model.SessionId) || string.IsNullOrWhiteSpace(model.OTP))
                return BadRequest("SessionId & OTP required");

            string url = $"https://2factor.in/API/V1/{apiKey}/SMS/VERIFY/{model.SessionId}/{model.OTP}";

            using (WebClient wc = new WebClient())
            {
                string response = wc.DownloadString(url);
                dynamic json = Newtonsoft.Json.JsonConvert.DeserializeObject(response);

                if (json.Status == "Success")
                    return Ok("OTP Verified ✅");

                return BadRequest("Invalid OTP ❌");
            }
        }
    }
}
