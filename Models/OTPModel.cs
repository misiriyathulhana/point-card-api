
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ultrapos.Models
{
    public class OTPModel
    {
        public string MobileNo { get; set; }
        public string OTP { get; set; }

        public string SessionId { get; set; }
    }
}