// an error the server sends back as {"error": msg} with this status
const fail = (msg, status = 400) => { const e = new Error(msg); e.status = status; throw e; };

module.exports = { fail };
