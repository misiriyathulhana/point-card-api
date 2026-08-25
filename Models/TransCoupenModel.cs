
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ultrapos.Models
{
    using System;

    public class TransCoupenModel
    {
        public string CoupenID { get; set; }
        public string MemberID { get; set; }
        public DateTime TransDate { get; set; }
        public decimal CoupenValue { get; set; }

        public string MemberName { get; set; }
        public string MobileNo { get; set; }

        public DateTime DeviceDateTime { get; set; }
        public decimal Latitude { get; set; }
        public decimal Longitude { get; set; }
    }


    public class UpdateVoucherRequest
    {
        public string VoucherID { get; set; }
        public string InvoiceID { get; set; }
        public DateTime Date { get; set; }

        
    }


}