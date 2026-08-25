
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ultrapos.Models
{
    public class RevertVoucherRequest
    {
        public string VoucherID { get; set; }
        public string InvoiceID { get; set; }
        public string Reason { get; set; }   // optional (for logging)
    }

}