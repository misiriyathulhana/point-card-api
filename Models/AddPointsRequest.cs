
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ultrapos.Models
{
    public class AddPointsRequest
    {
        public string InvoiceNo { get; set; }
        public string MemberID { get; set; }      // optional
        public string MobileNo { get; set; }      // optional
        public decimal BillAmount { get; set; }
        public DateTime DeviceDateTime { get; set; }
    }

}