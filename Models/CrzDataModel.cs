
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ultrapos.Models
{
    using System;

    public class CrzDataModel
    {
        public decimal InvoiceAmount { get; set; }
        public decimal DiscountAmt { get; set; }
        public string DiscBarcode { get; set; }
        public string MemberID { get; set; }
        public string InvoiceID { get; set; }
        public DateTime CrzDateTime { get; set; }
        public string MobileNo { get; set; }
    }

}