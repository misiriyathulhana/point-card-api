
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ultrapos.Models
{
    using System;

    public class TransPointsModel
    {
        public string InvoiceNo { get; set; }
        public string MemberID { get; set; }
        public double CardAmount { get; set; }
        public double CardPoints { get; set; }
        public string CrzStatus { get; set; }
        public DateTime UpdateDateTime { get; set; }
        public string CrzTransID { get; set; }
        public int CrzID { get; set; }
    }

}